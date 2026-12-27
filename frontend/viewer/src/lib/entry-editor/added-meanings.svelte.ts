import type {IEntry, IMiniLcmJsInvokable, ISense} from '$lib/dotnet-types';
import {findMergedInto} from '$lib/merge/merge-undo.svelte';
import {AppNotification} from '$lib/notifications/notifications';
import {type SaveHandler, useSaveHandler} from '$lib/services/save-event-service.svelte';
import {useProjectContext} from '$project/project-context.svelte';
import {gt} from 'svelte-i18n-lingui';
import {copy} from './copy';
import {senseForEntry} from './duplicate-check/add-meaning';

export type AddMeaningResult = {entry: IEntry, sense: ISense} | {gone: true, mergedInto?: IEntry};
/** What a try has sent. If it failed after that, the meaning may be there all the same */
export type SentMeaning = {entryId: string, typed: ISense, sense: ISense};
type Api = Pick<IMiniLcmJsInvokable, 'getEntry' | 'createSense' | 'updateSense' | 'deleteSense' | 'getMergedInto'>;

const symbol = Symbol.for('fw-lite-added-meanings');
export function useAddedMeanings(): AddedMeanings {
  const projectContext = useProjectContext();
  const saveHandler = useSaveHandler();
  return projectContext.getOrAdd(symbol, () => new AddedMeanings(() => projectContext.api, saveHandler));
}

/** Meanings that were typed for a new word and added to an existing one instead */
export class AddedMeanings {
  /** The meaning that its word should show when it opens */
  toShow = $state.raw<{entryId: string, senseId: string}>();
  #dismissOffer?: () => void;

  constructor(private getApi: () => Api, private saveHandler: SaveHandler) {
    // An offer stays for days, and undoing needs its project
    $effect(() => () => this.#dismissOffer?.());
  }

  /** @param options.sent what the last try passed to `onSending`, if that one failed. A meaning that did arrive isn't added again */
  async add(target: Pick<IEntry, 'id'>, typed: ISense, options: {sent?: SentMeaning, onSending?: (sent: SentMeaning) => void} = {}): Promise<AddMeaningResult> {
    const api = this.getApi();
    const arrived = options.sent && await this.#update(options.sent, typed);
    if (arrived) return arrived;
    if (!await api.getEntry(target.id)) return this.#gone(target.id);

    const sense = senseForEntry(typed, target.id);
    options.onSending?.({entryId: target.id, typed, sense});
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
    return {entry, sense: copy(entry.senses.find(({id}) => id === sense.id)!)};
  }

  async #update({entryId, typed: typedBefore, sense}: SentMeaning, typed: ISense): Promise<AddMeaningResult | undefined> {
    const entry = await this.#entryWith(sense.id, entryId);
    const before = entry?.senses.find(({id}) => id === sense.id);
    if (!entry || !before) return undefined;
    if (JSON.stringify(typed) === JSON.stringify(typedBefore)) return {entry, sense: copy(before)};
    const after = {...typed, id: before.id, entryId: entry.id, exampleSentences: before.exampleSentences};
    await this.saveHandler.handleSave(() => this.getApi().updateSense(entry.id, before, after));
    return {entry: {...entry, senses: entry.senses.map(other => other === before ? after : other)}, sense: copy(after)};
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

  /** @param confirmEdited asked before a meaning is removed that somebody has changed or linked since */
  offerUndo(message: string, entryId: string, added: ISense, confirmEdited: () => Promise<boolean>): void {
    this.#dismissOffer?.();
    let undoing = false;
    const dismiss = this.#dismissOffer = AppNotification.displayAction(message, {
      label: gt`Undo`,
      callback: () => {
        if (undoing) return;
        undoing = true;
        void this.#undo(entryId, added, confirmEdited)
          .then(done => { if (done) dismiss(); })
          .finally(() => undoing = false);
      },
    }, 'success');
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
