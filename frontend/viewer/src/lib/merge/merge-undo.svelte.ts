import type {IEntry, IMiniLcmJsInvokable} from '$lib/dotnet-types';
import {AppNotification} from '$lib/notifications/notifications';
import {onConnectionRestored} from '$lib/services/backend-connection';
import {type EventBus, useEventBus, useProjectEventBus} from '$lib/services/event-bus';
import {useSaveHandler} from '$lib/services/save-event-service.svelte';
import {type ProjectContext, useProjectContext} from '$project/project-context.svelte';
import {resource, type Getter} from 'runed';
import {gt} from 'svelte-i18n-lingui';

const symbol = Symbol.for('fw-lite-merge-undo');
export function useMergeUndo(): MergeUndo {
  const projectContext = useProjectContext();
  const saveHandler = useSaveHandler();
  const eventBus = useEventBus();
  return projectContext.getOrAdd(symbol, () => new MergeUndo(projectContext, saveHandler, eventBus));
}

export class MergeUndo {
  // eslint-disable-next-line svelte/prefer-svelte-reactivity -- nothing shows it
  #running = new Map<string, Promise<void>>();
  /** The open message. There is only one, or they would pile up over the page while somebody works through duplicates */
  #offer?: {mergedId: string, dismiss: () => void};
  /** How to stop watching a merged word. The message goes after a while, but a merge can still turn out not to have lasted. */
  // eslint-disable-next-line svelte/prefer-svelte-reactivity -- nothing shows it
  #watched = new Map<string, () => void>();

  constructor(private projectContext: ProjectContext, private saveHandler: ReturnType<typeof useSaveHandler>,
    private eventBus: Pick<EventBus, 'onProjectEntriesChanged'>) {
    // Undoing needs its project
    $effect(() => () => {
      this.#offer?.dismiss();
      this.#watched.forEach(stop => stop());
    });
  }

  /** Brings a merged word back. Pressing twice does it once. */
  undo(mergedId: string): Promise<void> {
    let undo = this.#running.get(mergedId);
    if (!undo) {
      undo = this.saveHandler.handleSave(() => this.projectContext.api.undoMergeEntries(mergedId))
        .then(() => this.#forget(mergedId)).finally(() => this.#running.delete(mergedId));
      this.#running.set(mergedId, undo);
    }
    return undo;
  }

  /** @param name the merged word */
  offer(message: string, mergedId: string, name: string, onundone: () => void): void {
    this.#offer?.dismiss();
    this.#forget(mergedId);
    const dismiss = AppNotification.displayAction(message, {
      label: gt`Undo`,
      callback: () => {
        void this.undo(mergedId).then(onundone);
        return {dismiss: true};
      },
    }, {type: 'success', timeout: 'long', description: this.projectContext.projectData?.fwProjectId
      ? gt`You can also undo it later in the history of the word that stayed. Once FieldWorks Classic has the merge, some of its information can't come back.`
      : gt`You can also undo it later in the history of the word that stayed.`});
    this.#offer = {mergedId, dismiss};
    this.#watched.set(mergedId, this.eventBus.onProjectEntriesChanged(this.projectContext.projectCode, ({changedEntryIds}) => {
      if (changedEntryIds.includes(mergedId)) void this.#checkStillMerged(mergedId, name);
    }));
  }

  /** What arrives in a sync can turn a merge into nothing, or somebody else undoes it. The message would then say what isn't true any more */
  async #checkStillMerged(mergedId: string, name: string): Promise<void> {
    const isBack = !!await this.projectContext.api.getEntry(mergedId);
    if (!isBack || this.#running.has(mergedId) || !this.#watched.has(mergedId)) return;
    this.#forget(mergedId);
    AppNotification.display(gt`${name} is there again, because somebody else changed one of the two words or undid the merge.`, 'warning');
  }

  #forget(mergedId: string): void {
    if (this.#offer?.mergedId === mergedId) {
      this.#offer.dismiss();
      this.#offer = undefined;
    }
    this.#watched.get(mergedId)?.();
    this.#watched.delete(mergedId);
  }
}

/** Where a word that doesn't exist (any more) was merged. `entry` is missing when that one was deleted since. */
export async function findMergedInto(api: Pick<IMiniLcmJsInvokable, 'getMergedInto' | 'getEntry'>, entryId: string): Promise<{entry?: IEntry} | undefined> {
  const intoId = await api.getMergedInto(entryId);
  if (!intoId) return undefined;
  return {entry: await api.getEntry(intoId) ?? undefined};
}

/** For a word that doesn't exist: whether it was merged, which decides between "Undo merge" and "Restore". */
export function useMergedInto(missingId: Getter<string | undefined>) {
  const projectContext = useProjectContext();
  const found = resource(missingId, async (id) => id ? {id, into: await findMergedInto(projectContext.api, id)} : undefined);
  // The other word can be deleted, merged or renamed too
  useProjectEventBus().onEntriesChanged(() => {
    if (missingId()) void found.refetch();
  });
  // The question was never answered when the connection dropped meanwhile
  onConnectionRestored(() => {
    if (missingId()) void found.refetch();
  });
  const current = $derived(found.current?.id === missingId() ? found.current : undefined);
  return {
    /** Undefined until it is known, and for a word that exists */
    get state(): 'merged' | 'deleted' | undefined {
      if (!missingId()) return undefined;
      if (found.error) return 'deleted';
      return current && (current.into ? 'merged' : 'deleted');
    },
    /** The word it is in now, if that still exists */
    get entry(): IEntry | undefined {
      return current?.into?.entry;
    },
  };
}
