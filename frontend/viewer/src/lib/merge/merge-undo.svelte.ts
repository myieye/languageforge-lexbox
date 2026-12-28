import type {IEntry, IMiniLcmJsInvokable} from '$lib/dotnet-types';
import {AppNotification} from '$lib/notifications/notifications';
import {useProjectEventBus} from '$lib/services/event-bus';
import {useSaveHandler} from '$lib/services/save-event-service.svelte';
import {type ProjectContext, useProjectContext} from '$project/project-context.svelte';
import {resource, type Getter} from 'runed';
import {gt} from 'svelte-i18n-lingui';

const symbol = Symbol.for('fw-lite-merge-undo');
export function useMergeUndo(): MergeUndo {
  const projectContext = useProjectContext();
  const saveHandler = useSaveHandler();
  return projectContext.getOrAdd(symbol, () => new MergeUndo(projectContext, saveHandler));
}

export class MergeUndo {
  // eslint-disable-next-line svelte/prefer-svelte-reactivity -- nothing shows it
  #running = new Map<string, Promise<void>>();
  // eslint-disable-next-line svelte/prefer-svelte-reactivity -- nothing shows it
  #offers = new Map<string, () => void>();

  constructor(private projectContext: ProjectContext, private saveHandler: ReturnType<typeof useSaveHandler>) {
    // An offer stays for days, and undoing needs its project
    $effect(() => () => this.#offers.forEach(dismiss => dismiss()));
  }

  /** Brings a merged word back. Pressing twice does it once. */
  undo(mergedId: string): Promise<void> {
    let undo = this.#running.get(mergedId);
    if (!undo) {
      undo = this.saveHandler.handleSave(() => this.projectContext.api.undoMergeEntries(mergedId))
        .then(() => this.#dismiss(mergedId)).finally(() => this.#running.delete(mergedId));
      this.#running.set(mergedId, undo);
    }
    return undo;
  }

  offer(message: string, mergedId: string, onundone: () => void): void {
    this.#dismiss(mergedId);
    this.#offers.set(mergedId, AppNotification.displayAction(message, {
      label: gt`Undo`,
      callback: () => {
        void this.undo(mergedId).then(onundone);
        return {dismiss: true};
      },
    }, {type: 'success', description: gt`You can also undo it later in the history of the word that stayed.`}));
  }

  #dismiss(mergedId: string): void {
    this.#offers.get(mergedId)?.();
    this.#offers.delete(mergedId);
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
