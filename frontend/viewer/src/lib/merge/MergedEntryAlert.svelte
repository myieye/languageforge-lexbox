<script lang="ts">
  import * as Alert from '$lib/components/ui/alert';
  import {Button} from '$lib/components/ui/button';
  import {Icon} from '$lib/components/ui/icon';
  import type {IEntry} from '$lib/dotnet-types';
  import {useFeatures} from '$lib/services/feature-service';
  import {entryBrowseParams} from '$lib/utils/search-params';
  import {useViewService} from '$lib/views/view-service.svelte';
  import {pt} from '$lib/views/view-text';
  import {navigate, useRouter} from 'svelte-routing';
  import {t} from 'svelte-i18n-lingui';
  import {useMergeLabels} from './merge-labels';
  import UndoMergeNote from './UndoMergeNote.svelte';

  /** Shown on a word that somebody merged into another one while it was open. */
  const {mergedId, into, unsaved = false, onundo}: {
    mergedId: string;
    /** The word it is in now. Missing: that one was deleted since. */
    into?: IEntry;
    /** Something was typed that could not be saved any more */
    unsaved?: boolean;
    onundo: () => Promise<void>;
  } = $props();

  const features = useFeatures();
  const viewService = useViewService();
  const labels = useMergeLabels();
  const {base} = useRouter();
  const view = $derived(viewService.currentView);
  const noteId = $props.id();
  let undoing = $state(false);

  async function undo() {
    undoing = true;
    try {
      await onundo();
    } finally {
      undoing = false;
    }
  }
</script>

<Alert.Root data-testid="merged-entry-alert">
  <Icon icon="i-mdi-call-merge" />
  <Alert.Description class="w-full gap-2 text-foreground">
    <p class="wrap-anywhere">
      {#if into}
        {pt($t`This entry was merged into ${labels.word(into)}.`, $t`This word was merged into ${labels.word(into)}.`, view)}
      {:else}
        {pt($t`This entry was merged into another entry. That one was deleted later.`, $t`This word was merged into another word. That one was deleted later.`, view)}
      {/if}
    </p>
    {#if unsaved}
      <p class="font-medium">
        {features.undoMergeEntries ? $t`Your last edit wasn't saved. Undo the merge to save it, or copy it before you leave.` : $t`Your last edit wasn't saved. Copy it before you leave.`}
      </p>
    {/if}
    <div class="flex flex-wrap gap-2">
      {#if into}
        <Button size="sm" class="max-md:min-h-11" onclick={() => navigate(`${$base.uri}/browse?${entryBrowseParams(into.id)}`)}>{$t`Go to ${labels.word(into)}`}</Button>
      {/if}
      {#if features.undoMergeEntries}
        <Button size="sm" class="max-md:min-h-11" variant="secondary" onclick={undo} loading={undoing} aria-describedby={noteId}>{$t`Undo merge`}</Button>
      {/if}
    </div>
    {#if features.undoMergeEntries}
      <UndoMergeNote id={noteId} {mergedId} />
    {/if}
  </Alert.Description>
</Alert.Root>
