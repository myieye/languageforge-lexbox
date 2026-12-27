<script lang="ts">
  import {Button} from '$lib/components/ui/button';
  import type {IChangeEntity} from '$lib/dotnet-types';
  import {AppNotification} from '$lib/notifications/notifications';
  import {useFeatures} from '$lib/services/feature-service';
  import {useProjectEventBus} from '$lib/services/event-bus';
  import {useMiniLcmApi} from '$lib/services/service-provider';
  import {resource} from 'runed';
  import {t} from 'svelte-i18n-lingui';
  import {mergedEntryOf} from './merge-change';
  import {useMergeUndo} from './merge-undo.svelte';

  /** For changes in the history or activity. Shows nothing unless they merge two words that are still merged. */
  const {changes}: {changes: IChangeEntity[]} = $props();

  const features = useFeatures();
  const api = useMiniLcmApi();
  const mergeUndo = useMergeUndo();
  const merge = $derived(features.undoMergeEntries ? changes.map(mergedEntryOf).find(merge => !!merge) : undefined);

  const canUndo = resource(() => merge, async (merge) => {
    if (!merge) return false;
    const into = await api.getMergedInto(merge.mergedId);
    if (!into) return false;
    // It can have been undone, and then merged into another word
    return into === merge.intoId || into === await api.getMergedInto(merge.intoId);
  });
  useProjectEventBus().onEntriesChanged(() => void canUndo.refetch());

  let undoing = $state(false);
  async function undo() {
    if (!merge) return;
    undoing = true;
    try {
      await mergeUndo.undo(merge.mergedId);
      AppNotification.display($t`The merge was undone`, {type: 'success', timeout: 'long'});
    } finally {
      undoing = false;
    }
  }
</script>

{#if canUndo.current}
  <div class="basis-full">
    <Button variant="secondary" size="sm" icon="i-mdi-undo" loading={undoing} onclick={undo}>{$t`Undo merge`}</Button>
  </div>
{/if}
