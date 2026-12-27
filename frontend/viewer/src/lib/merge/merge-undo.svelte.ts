import type {IEntry, IMiniLcmJsInvokable} from '$lib/dotnet-types';
import {AppNotification} from '$lib/notifications/notifications';
import {useSaveHandler} from '$lib/services/save-event-service.svelte';
import {type ProjectContext, useProjectContext} from '$project/project-context.svelte';
import {gt} from 'svelte-i18n-lingui';

const symbol = Symbol.for('fw-lite-merge-undo');
export function useMergeUndo(): MergeUndo {
  const projectContext = useProjectContext();
  const saveHandler = useSaveHandler();
  return projectContext.getOrAdd(symbol, () => new MergeUndo(projectContext, saveHandler));
}

export class MergeUndo {
  #running = new Map<string, Promise<void>>();
  #offers = new Set<() => void>();

  constructor(private projectContext: ProjectContext, private saveHandler: ReturnType<typeof useSaveHandler>) {
    // An offer stays for days, and undoing needs its project
    $effect(() => () => this.#offers.forEach(dismiss => dismiss()));
  }

  /** Brings a merged word back. Pressing twice does it once. */
  undo(mergedId: string): Promise<void> {
    let undo = this.#running.get(mergedId);
    if (!undo) {
      undo = this.saveHandler.handleSave(() => this.projectContext.api.undoMergeEntries(mergedId))
        .then(() => {}).finally(() => this.#running.delete(mergedId));
      this.#running.set(mergedId, undo);
    }
    return undo;
  }

  offer(message: string, mergedId: string, onundone: () => void): void {
    const dismiss = AppNotification.displayAction(message, {
      label: gt`Undo`,
      callback: () => {
        this.#offers.delete(dismiss);
        void this.undo(mergedId).then(onundone);
        return {dismiss: true};
      },
    }, {type: 'success', description: gt`You can also undo it later in the history of the word that stayed.`});
    this.#offers.add(dismiss);
  }
}

/** Where a word that doesn't exist (any more) was merged. `entry` is missing when that one was deleted since. */
export async function findMergedInto(api: IMiniLcmJsInvokable, entryId: string): Promise<{entry?: IEntry} | undefined> {
  const intoId = await api.getMergedInto(entryId);
  if (!intoId) return undefined;
  return {entry: await api.getEntry(intoId) ?? undefined};
}
