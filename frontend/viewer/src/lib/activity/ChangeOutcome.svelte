<script lang="ts">
  import * as Alert from '$lib/components/ui/alert';
  import {Icon} from '$lib/components/ui/icon';
  import type {IChangeContext, IChangeEntity} from '$lib/dotnet-types';
  import {isMerge} from '$lib/merge/merge-change';
  import {useViewService} from '$lib/views/view-service.svelte';
  import {pt} from '$lib/views/view-text';
  import type {Snippet} from 'svelte';
  import {t} from 'svelte-i18n-lingui';
  import ActivityItemChangePreview from './ActivityItemChangePreview.svelte';
  import {isDelete} from './change-header';

  /** What became of a merge, its undo or a delete, which can be more or less than its author saw. */
  const {context, change, hideEntryActions = false, children}: {
    context: IChangeContext;
    change: IChangeEntity;
    hideEntryActions?: boolean;
    /** The preview of the change itself */
    children: Snippet;
  } = $props();

  const viewService = useViewService();
</script>

{#if context.hadNoEffect}
  <Alert.Root class="mb-3" data-testid="change-had-no-effect">
    <Icon icon="i-mdi-information-outline" />
    <Alert.Description class="text-foreground">
      {#if isMerge(change)}
        {$t`These two weren't merged, because somebody else had merged, linked or deleted one of them in the meantime. If both are still there, you can merge them again.`}
      {:else}
        {$t`This merge wasn't undone, because somebody else had merged or deleted one of the two in the meantime.`}
      {/if}
    </Alert.Description>
  </Alert.Root>
{/if}
{@render children()}
{#each context.others ?? [] as other (other.snapshot?.id)}
  <div class="mt-4 border-t pt-4" data-testid="change-other">
    {#if isDelete(change)}
      <p class="mb-2 text-sm text-muted-foreground">
        {pt($t`This entry had been merged into the deleted one. Whoever deleted that one hadn't received the merge yet, so this entry is back.`,
            $t`This word had been merged into the deleted one. Whoever deleted that one hadn't received the merge yet, so this word is back.`, viewService.currentView)}
      </p>
    {/if}
    <ActivityItemChangePreview context={other} {hideEntryActions} />
  </div>
{/each}
