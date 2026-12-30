<script lang="ts">
  import {Button} from '$lib/components/ui/button';
  import type {IChangeEntity} from '$lib/dotnet-types';
  import {AppNotification} from '$lib/notifications/notifications';
  import {useFeatures} from '$lib/services/feature-service';
  import {useProjectEventBus} from '$lib/services/event-bus';
  import {useMiniLcmApi} from '$lib/services/service-provider';
  import {resource} from 'runed';
  import {t} from 'svelte-i18n-lingui';
  import {mergedEntryIdOf} from './merge-change';
  import {useMergeUndo} from './merge-undo.svelte';
  import UndoMergeNote from './UndoMergeNote.svelte';

  /** For changes in the history or activity. Shows nothing unless they merge two words that are still merged. */
  const {changes, onundone}: {changes: IChangeEntity[], onundone?: () => void} = $props();

  const features = useFeatures();
  const api = useMiniLcmApi();
  const mergeUndo = useMergeUndo();
  const change = $derived(features.undoMergeEntries ? changes.find(mergedEntryIdOf) : undefined);

  // It can have been undone, and the word merged again since. Undoing takes back the last merge, so only that one offers it
  const mergedId = resource(() => change, async (change) => {
    const id = change && mergedEntryIdOf(change);
    return id && await api.getMergeCommit(id) === change.commitId ? id : undefined;
  });
  useProjectEventBus().onEntriesChanged(() => void mergedId.refetch());

  const noteId = $props.id();
  let undoing = $state(false);
  async function undo() {
    if (!mergedId.current) return;
    undoing = true;
    try {
      await mergeUndo.undo(mergedId.current);
      onundone?.();
      AppNotification.display($t`The merge was undone`, {type: 'success', timeout: 'long'});
    } finally {
      undoing = false;
    }
  }
</script>

{#if mergedId.current}
  <div class="flex basis-full flex-col items-start gap-1">
    <Button variant="secondary" size="sm" icon="i-mdi-undo" loading={undoing} onclick={undo} aria-describedby={noteId}>{$t`Undo merge`}</Button>
    <UndoMergeNote id={noteId} mergedId={mergedId.current} />
  </div>
{/if}
