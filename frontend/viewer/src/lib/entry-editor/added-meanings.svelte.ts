import type {IEntry, IMiniLcmJsInvokable, ISense} from '$lib/dotnet-types';
import {findMergedInto} from '$lib/merge/merge-undo.svelte';
import {AppNotification} from '$lib/notifications/notifications';
import {type SaveHandler, useSaveHandler} from '$lib/services/save-event-service.svelte';
import {useProjectContext} from '$project/project-context.svelte';
import {gt} from 'svelte-i18n-lingui';
import {copy} from './copy';
import {senseForEntry} from './duplicate-check/add-meaning';

export type AddMeaningResult = {entry: IEntry, sense: ISense} | {gone: true, mergedInto?: IEntry};
type Api = Pick<IMiniLcmJsInvokable, 'getEntry' | 'createSense' | 'deleteSense' | 'getMergedInto'>;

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

  async add(target: Pick<IEntry, 'id'>, typed: ISense): Promise<AddMeaningResult> {
    const api = this.getApi();
    if (!await api.getEntry(target.id)) return this.#gone(target.id);

    const sense = senseForEntry(typed, target.id);
    let entryId = target.id;
    await this.saveHandler.handleSave(async () => {
      try {
        await api.createSense(target.id, sense);
      } catch (e) {
        // Merged away just now: the meaning went along to the other word, although creating it failed
        const merged = await findMergedInto(api, target.id);
        if (!merged?.entry?.senses.some(({id}) => id === sense.id)) throw e;
        entryId = merged.entry.id;
      }
    });
    const entry = await api.getEntry(entryId);
    const added = entry?.senses.find(({id}) => id === sense.id);
    if (!entry || !added) return this.#gone(target.id);
    return {entry, sense: copy(added)};
  }

  async #gone(entryId: string): Promise<AddMeaningResult> {
    return {gone: true, mergedInto: (await findMergedInto(this.getApi(), entryId))?.entry};
  }

  /** @param confirmEdited asked before a meaning is removed that somebody has changed since */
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
    const api = this.getApi();
    const entry = await api.getEntry(entryId) ?? (await findMergedInto(api, entryId))?.entry;
    const current = entry?.senses.find(({id}) => id === added.id);
    if (!current) {
      AppNotification.display(gt`There was nothing to undo, because it is no longer there.`);
      return true;
    }
    const isEdited = JSON.stringify({...current, entryId}) !== JSON.stringify({...added, entryId});
    if (isEdited && !await confirmEdited()) return false;
    await this.saveHandler.handleSave(() => api.deleteSense(entry!.id, added.id));
    return true;
  }
}
