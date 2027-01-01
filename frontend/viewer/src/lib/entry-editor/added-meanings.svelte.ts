import type {IEntry, IMiniLcmJsInvokable, IRichString, ISense} from '$lib/dotnet-types';
import {findMergedInto} from '$lib/merge/merge-undo.svelte';
import {AppNotification} from '$lib/notifications/notifications';
import {type OpenNotice, useOpenNotice} from '$lib/restore/open-notice';
import {type SaveHandler, useSaveHandler} from '$lib/services/save-event-service.svelte';
import {useProjectContext} from '$project/project-context.svelte';
import {gt} from 'svelte-i18n-lingui';
import {asString} from '$project/data/writing-system-service.svelte';
import {copy} from './copy';
import {senseForEntry} from './duplicate-check/add-meaning';

export type AddMeaningResult = {entry: IEntry, sense: ISense}
  /** An earlier try did add it, to another word than the one that was picked now */
  | {elsewhere: true, entry: IEntry, sense: ISense}
  | {gone: true, mergedInto?: IEntry};
/** What a try has sent. If it failed after that, the meaning may be there all the same */
export type SentMeaning = {
  entryId: string,
  sense: ISense,
  /** A later change of it, which may have arrived as well */
  changed?: ISense,
  /** The user was told that it is there, and picked another word */
  isKnown?: boolean,
};
type Api = Pick<IMiniLcmJsInvokable, 'getEntry' | 'createSense' | 'updateSense' | 'deleteSense' | 'getMergedInto'>;

const symbol = Symbol.for('fw-lite-added-meanings');
export function useAddedMeanings(): AddedMeanings {
  const projectContext = useProjectContext();
  const saveHandler = useSaveHandler();
  const openNotice = useOpenNotice();
  return projectContext.getOrAdd(symbol, () => new AddedMeanings(() => projectContext.api, saveHandler, openNotice));
}

function meaningOf(entry: IEntry, senseId: string): ISense {
  return copy(entry.senses.find(({id}) => id === senseId)!);
}

/** Apart from what the backend changes when it stores it: accents, empty texts and the order of the writing systems */
function sameMeaning(a: ISense, b: ISense): boolean {
  const texts = (value: Record<string, string | IRichString>) => Object.entries(value)
    .map(([wsId, text]) => [wsId, asString(text)?.normalize()]).filter(([, text]) => text).sort();
  const content = (sense: ISense) => JSON.stringify([
    texts(sense.gloss), texts(sense.definition), sense.partOfSpeechId ?? null,
    sense.semanticDomains.map(({id}) => id).sort(), sense.exampleSentences, sense.pictures ?? [],
    Object.entries(sense.customFields?.texts ?? {}).map(([fieldId, value]) => [fieldId, texts(value)] as const).filter(([, value]) => value.length).sort(),
  ]);
  return content(a) === content(b);
}

/** Meanings that were typed for a new word and added to an existing one instead */
export class AddedMeanings {
  /** The meaning that its word should show when it opens */
  toShow = $state.raw<{entryId: string, senseId: string}>();

  constructor(private getApi: () => Api, private saveHandler: SaveHandler, private openNotice: Pick<OpenNotice, 'showForAdded' | 'dismiss'>) {}

  /** @param options.sent what the last try passed to `onSending`, if that one failed. A meaning that did arrive isn't added again */
  async add(target: Pick<IEntry, 'id'>, typed: ISense, options: {sent?: SentMeaning, onSending?: (sent: SentMeaning) => void} = {}): Promise<AddMeaningResult> {
    const api = this.getApi();
    const arrived = options.sent && await this.#arrived(target, typed, options.sent, options.onSending);
    if (arrived) return arrived;
    if (!await api.getEntry(target.id)) return this.#gone(target.id);

    const sense = senseForEntry(typed, target.id);
    options.onSending?.({entryId: target.id, sense});
    const entry = await this.saveHandler.handleSave(async () => {
      try {
        await api.createSense(target.id, sense);
      } catch (e) {
        // Merged away just now: the meaning went along to the other word, although creating it failed
        const entry = await this.#entryWith(sense.id, target.id);
        if (!entry) throw e;
        return entry;
      }
      return this.#entryWith(sense.id, target.id);
    });
    if (!entry) return this.#gone(target.id);
    return {entry, sense: meaningOf(entry, sense.id)};
  }

  /** What an earlier try sent, if it did arrive */
  async #arrived(target: Pick<IEntry, 'id'>, typed: ISense, sent: SentMeaning, onSending?: (sent: SentMeaning) => void): Promise<AddMeaningResult | undefined> {
    const entry = await this.#entryWith(sent.sense.id, sent.entryId);
    if (!entry) return undefined;
    const stored = meaningOf(entry, sent.sense.id);
    const sense = sent.changed && sameMeaning(stored, sent.changed) ? sent.changed : sent.sense;
    // As it was sent, the undo finds what somebody else changed since, and asks
    const isUntouched = sameMeaning(stored, sense);
    if (target.id !== sent.entryId && target.id !== entry.id) {
      if (sent.isKnown) return undefined;
      onSending?.({...sent, isKnown: true});
      return {elsewhere: true, entry, sense: isUntouched ? stored : sense};
    }

    const after = {...typed, id: sense.id, entryId: entry.id, exampleSentences: sense.exampleSentences};
    if (sameMeaning(sense, after)) return {entry, sense: isUntouched ? stored : sense};
    onSending?.({...sent, changed: after});
    // Compared with what was sent, so that only what was typed since is written
    await this.saveHandler.handleSave(() => this.getApi().updateSense(entry.id, {...sense, entryId: entry.id}, after));
    const updated = await this.#entryWith(sense.id, entry.id);
    if (!updated) return this.#gone(entry.id);
    return {entry: updated, sense: isUntouched ? meaningOf(updated, sense.id) : after};
  }

  /** The entry that has the meaning, also when it was merged into another one */
  async #entryWith(senseId: string, entryId: string): Promise<IEntry | undefined> {
    const api = this.getApi();
    const entry = await api.getEntry(entryId) ?? (await findMergedInto(api, entryId))?.entry;
    return entry?.senses.some(({id}) => id === senseId) ? entry : undefined;
  }

  async #gone(entryId: string): Promise<AddMeaningResult> {
    return {gone: true, mergedInto: (await findMergedInto(this.getApi(), entryId))?.entry};
  }

  /**
   * It goes after a while: the meaning can also be deleted in its word.
   * @param confirmEdited asked before a meaning is removed that somebody has changed or linked since
   */
  offerUndo(message: string, entryId: string, added: ISense, confirmEdited: () => Promise<boolean>): void {
    let undoing = false;
    this.openNotice.showForAdded(added.id, () => AppNotification.displayAction(message, {
      label: gt`Undo`,
      callback: () => {
        if (undoing) return;
        undoing = true;
        void this.#undo(entryId, added, confirmEdited)
          .then(done => { if (done) this.openNotice.dismiss(added.id); })
          .finally(() => undoing = false);
      },
    }, {type: 'success', timeout: 'long'}));
  }

  async #undo(entryId: string, added: ISense, confirmEdited: () => Promise<boolean>): Promise<boolean> {
    const entry = await this.#entryWith(added.id, entryId);
    if (!entry) {
      AppNotification.display(gt`There was nothing to undo, because it is no longer there.`);
      return true;
    }
    const current = entry.senses.find(({id}) => id === added.id);
    // Deleting it would delete these links too
    const isLinked = entry.complexForms.some(link => link.componentSenseId === added.id) || entry.variants.some(link => link.mainSenseId === added.id);
    const isEdited = JSON.stringify({...current, entryId}) !== JSON.stringify({...added, entryId});
    if ((isEdited || isLinked) && !await confirmEdited()) return false;
    await this.saveHandler.handleSave(() => this.getApi().deleteSense(entry.id, added.id));
    return true;
  }
}
