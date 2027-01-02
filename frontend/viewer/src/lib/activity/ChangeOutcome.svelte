<script lang="ts">
  import * as Alert from '$lib/components/ui/alert';
  import {Icon} from '$lib/components/ui/icon';
  import type {IChangeContext, IChangeEntity} from '$lib/dotnet-types';
  import {isMerge, isNewLink} from '$lib/merge/merge-change';
  import {useViewService} from '$lib/views/view-service.svelte';
  import {pt} from '$lib/views/view-text';
  import type {Snippet} from 'svelte';
  import {t} from 'svelte-i18n-lingui';
  import ActivityItemChangePreview from './ActivityItemChangePreview.svelte';
  import {isDelete} from './change-header';

  /** What became of a merge, its undo, a new link or a delete, which can be more or less than its author saw. */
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
        {$t`These two were not merged. Somebody else merged, linked or deleted one of them first. If both are still there, you can merge them again.`}
      {:else if isNewLink(change)}
        {pt($t`This link was not added. Somebody else deleted one of the two entries first, or linked them so that this link would make a circle.`,
            $t`This link was not added. Somebody else deleted one of the two words first, or linked them so that this link would make a circle.`, viewService.currentView)}
      {:else}
        {$t`This merge was not undone. Somebody else merged or deleted one of the two first.`}
      {/if}
    </Alert.Description>
  </Alert.Root>
{/if}
{@render children()}
{#each context.others ?? [] as other (other.snapshot?.id)}
  <div class="mt-4 border-t pt-4" data-testid="change-other">
    {#if isDelete(change)}
      <p class="mb-2 text-sm text-muted-foreground">
        {pt($t`This entry was part of the deleted one. The person who deleted that one did not know about the merge, so this entry is back.`,
            $t`This word was part of the deleted one. The person who deleted that one did not know about the merge, so this word is back.`, viewService.currentView)}
      </p>
    {/if}
    <ActivityItemChangePreview context={other} {change} {hideEntryActions} />
  </div>
{/each}
