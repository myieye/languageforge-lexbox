import {gt} from 'svelte-i18n-lingui';
import {toast} from 'svelte-sonner';
import {type IUndoDepth, UndoOutcome} from '$lib/dotnet-types';
import {pickDuration} from '$lib/notifications/notifications';
import {useProjectEventBus} from '$lib/services/event-bus';
import {useFeatures} from '$lib/services/feature-service';
import {useHistoryService} from '$lib/services/history-service';
import {useWritingSystemService} from '$project/data';
import {useProjectContext} from '$project/project-context.svelte';
import {useViewService} from '$lib/views/view-service.svelte';

type Action = 'undo' | 'redo';
const TOAST_ID = 'undo-result';

/**
 * Undo and redo of the edits saved in this window.
 * @param showEntry opens the entry that changed, which may not be the open one
 */
export function useUndo(showEntry: (entryId: string) => void) {
  const historyService = useHistoryService();
  const eventBus = useProjectEventBus();
  const features = useFeatures();
  const projectContext = useProjectContext();
  const writingSystemService = useWritingSystemService();
  const viewService = useViewService();
  let depth = $state<IUndoDepth>({undo: 0, redo: 0});
  let running = false;
  const available = $derived(features.write && !!features.history && historyService.loaded);

  async function refresh() {
    if (available) depth = await historyService.getUndoDepth();
  }
  $effect(() => void refresh());
  // each edit tells the window about the entries it changed; the depth waits for the edit to end
  eventBus.onEntryUpdated(() => void refresh());
  eventBus.onEntryDeleted(() => void refresh());

  async function run(action: Action, commit?: () => Promise<void> | undefined) {
    if (!available || running) return;
    running = true;
    try {
      // text that was just typed is the last edit
      await commit?.();
      const {outcome, entryIds, remaining} = await historyService[action]();
      depth = remaining;
      const entries = await Promise.all(entryIds.map(id => projectContext.api.getEntry(id)));
      const entry = entries.find(e => e && !e.deletedAt);
      if (entry && outcome !== UndoOutcome.NothingToUndo) showEntry(entry.id);
      const word = entry ? writingSystemService.viewBestHeadwordWithHomograph(entry, viewService.currentView) : undefined;
      tell(action, outcome, word || undefined);
    } finally {
      running = false;
    }
  }

  function tell(action: Action, outcome: UndoOutcome, word: string | undefined) {
    const redo = action === 'undo' && depth.redo > 0
      ? {label: gt`Redo`, onClick: () => void run('redo')}
      : undefined;
    switch (outcome) {
      case UndoOutcome.NothingToUndo:
        return void toast(action === 'undo' ? gt`Nothing to undo` : gt`Nothing to redo`, {id: TOAST_ID, action: undefined, duration: pickDuration('short')});
      case UndoOutcome.Done:
        return void toast(action === 'undo'
          ? word ? gt`Undone in ${word}` : gt`Undone`
          : word ? gt`Redone in ${word}` : gt`Redone`, {id: TOAST_ID, action: redo, duration: pickDuration('short')});
      case UndoOutcome.DoneInPart:
        return void toast.warning(gt`Only partly done. Someone else has changed the rest, so it was left as it is.`, {id: TOAST_ID, action: redo, duration: pickDuration('long')});
      case UndoOutcome.ChangedSince:
        return void toast.warning(gt`Nothing was changed, because someone else has changed this since.`, {id: TOAST_ID, action: undefined, duration: pickDuration('long')});
    }
  }

  return {
    get available() { return available; },
    get canUndo() { return depth.undo > 0; },
    get canRedo() { return depth.redo > 0; },
    undo: (commit?: () => Promise<void> | undefined) => run('undo', commit),
    redo: () => run('redo'),
  };
}

export type Undo = ReturnType<typeof useUndo>;
