<script lang="ts">
  import {t} from 'svelte-i18n-lingui';
  import type {IEntry, IExampleSentence, IHistoryLineItem, ISense, IVersionRestore} from '$lib/dotnet-types';
  import * as Dialog from '$lib/components/ui/dialog';
  import * as Editor from '$lib/components/editor';
  import {Button} from '$lib/components/ui/button';
  import {FormatDate} from '$lib/components/ui/format';
  import DiffEntryPrimitive from '$lib/entry-editor/diff-view/DiffEntryPrimitive.svelte';
  import DiffSensePrimitive from '$lib/entry-editor/diff-view/DiffSensePrimitive.svelte';
  import DiffExamplePrimitive from '$lib/entry-editor/diff-view/DiffExamplePrimitive.svelte';
  import {AppNotification} from '$lib/notifications/notifications';
  import {useHistoryService} from '$lib/services/history-service';
  import {useViewService} from '$lib/views/view-service.svelte';
  import {pt} from '$lib/views/view-text';
  import {useDescribeLeftOut} from './left-out';

  /** Shows what undoing a change or going back to a version changes, and does it. */
  let {row, plan, restoring = $bindable(false), oncancel, onrestored}: {
    row: IHistoryLineItem;
    plan: IVersionRestore;
    restoring?: boolean;
    oncancel: () => void;
    onrestored: () => void;
  } = $props();

  const historyService = useHistoryService();
  const viewService = useViewService();
  const describeLeftOut = useDescribeLeftOut();

  // Replaced when the object changed after the user saw this one
  let shown = $derived<IVersionRestore | undefined>(plan);
  let changedMeanwhile = $state(false);

  const kind = $derived('lexemeForm' in plan.current ? 'entry' : 'gloss' in plan.current ? 'sense' : 'example');

  async function restore() {
    if (!shown) return;
    restoring = true;
    try {
      if (await historyService.restoreVersion(row.commitId, row.entityId, shown)) {
        AppNotification.display(plan.undo ? $t`Change undone` : $t`Older version restored`, {type: 'success', timeout: 'short'});
        onrestored();
      } else {
        const plans = await historyService.getVersionRestores(row.commitId, row.entityId);
        shown = plan.undo ? plans.undo : plans.restore;
        changedMeanwhile = true;
      }
    } finally {
      restoring = false;
    }
  }

  // Going back to an older version doesn't cover them yet

  let title = $state<HTMLElement | null>(null);
  $effect(() => title?.focus());
</script>

<Dialog.DialogHeader>
  <Dialog.DialogTitle bind:ref={title} tabindex={-1} class="outline-hidden pe-6">
    {plan.undo ? $t`Undo this change?` : $t`Restore this version?`}
  </Dialog.DialogTitle>
  <Dialog.DialogDescription>
    <FormatDate date={row.timestamp} options={{dateStyle: 'medium', timeStyle: 'short'}} />
  </Dialog.DialogDescription>
</Dialog.DialogHeader>

<div class="grow overflow-auto space-y-4">
  <p role="status" class={changedMeanwhile ? 'font-semibold' : 'sr-only'}>
    {#if changedMeanwhile}
      {pt($t`This entry was changed in the meantime. Please check again.`, $t`This word was changed in the meantime. Please check again.`, viewService.currentView)}
    {/if}
  </p>
  {#if shown}
    <p class="text-sm text-muted-foreground">{$t`Green text comes back. Red, crossed-out text goes away.`}</p>
    <p class="text-sm text-muted-foreground">
      {#if plan.undo}
        {$t`Only this change goes back. Newer changes in other fields stay.`}
      {:else if kind === 'entry'}
        {pt($t`The entry's own fields go back to how they were then. Its senses, example sentences and links to other entries stay as they are now.`,
            $t`The word's own fields go back to how they were then. Its meanings, example sentences and links to other words stay as they are now.`, viewService.currentView)}
      {:else if kind === 'sense'}
        {pt($t`The sense's own fields go back to how they were then. Its example sentences stay as they are now.`,
            $t`The meaning's own fields go back to how they were then. Its example sentences stay as they are now.`, viewService.currentView)}
      {:else}
        {$t`All fields go back to how they were then. Translations that were added later stay.`}
      {/if}
    </p>
    <Editor.Root>
      <Editor.Grid>
        {#if kind === 'entry'}
          <DiffEntryPrimitive mode="changes" before={shown.current as IEntry} after={shown.restored as IEntry} />
        {:else if kind === 'sense'}
          <DiffSensePrimitive mode="changes" before={shown.current as ISense} after={shown.restored as ISense} />
        {:else}
          <DiffExamplePrimitive mode="changes" before={shown.current as IExampleSentence} after={shown.restored as IExampleSentence} />
        {/if}
      </Editor.Grid>
    </Editor.Root>
    {#if shown.leftOut.length}
      <div class="text-sm">
        <p>{$t`These can't come back, because they no longer exist:`}</p>
        <ul class="list-disc ps-5">
          {#each shown.leftOut as part, i (i)}
            <li>{describeLeftOut(part)}</li>
          {/each}
        </ul>
      </div>
    {/if}
  {:else}
    <p>{$t`There is nothing left to restore.`}</p>
  {/if}
</div>

<Dialog.DialogFooter class="max-sm:items-stretch">
  <Button variant="secondary" onclick={oncancel} disabled={restoring}>{$t`Cancel`}</Button>
  {#if shown}
    <Button icon={plan.undo ? 'i-mdi-undo' : 'i-mdi-restore'} onclick={restore} loading={restoring}>
      {plan.undo ? $t`Undo this change` : $t`Restore`}
    </Button>
  {/if}
</Dialog.DialogFooter>
