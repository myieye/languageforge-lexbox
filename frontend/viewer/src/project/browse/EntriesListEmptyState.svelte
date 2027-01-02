<script lang="ts">
  import {t} from 'svelte-i18n-lingui';
  import {cn} from '$lib/utils';
  import {useViewService} from '$lib/views/view-service.svelte';
  import {pt} from '$lib/views/view-text';
  import type {Snippet} from 'svelte';
  import HiddenByFilter from './HiddenByFilter.svelte';

  let {
    emptyDictionary = false,
    showDiacriticsHint,
    onIgnoreDiacritics,
    filtersActive = false,
    hiddenCount = 0,
    onClearFilters = undefined,
    onShowAll = undefined,
    class: className = undefined,
    children,
  }: {
    /** There are no entries at all, so nothing was searched for or filtered out */
    emptyDictionary?: boolean;
    showDiacriticsHint: boolean;
    onIgnoreDiacritics: () => void;
    filtersActive?: boolean;
    hiddenCount?: number;
    onClearFilters?: () => void;
    onShowAll?: () => void;
    class?: string;
    children?: Snippet;
  } = $props();

  const viewService = useViewService();
</script>

<div class={cn('text-muted-foreground', className)}>
  <div role="status">
  {#if emptyDictionary}
    <p class="font-medium text-foreground">{$t`Your dictionary starts here`}</p>
    <p class="mt-1">{pt($t`Add your first entry.`, $t`Add your first word.`, viewService.currentView)}</p>
  {:else}
    <p>{pt($t`No entries found`, $t`No words found`, viewService.currentView)}</p>
    <!-- Only what the user can undo: each line names a setting that narrows the list, and the way out of it. -->
    {#if showDiacriticsHint}
      <p class="mt-1 text-sm">
        {$t`Diacritics must match exactly.`}
        <button type="button" class="underline hover:text-foreground" onclick={onIgnoreDiacritics}>{$t`Ignore diacritics`}</button>
      </p>
    {/if}
    {#if filtersActive && onClearFilters}
      <p class="mt-1 text-sm">
        {$t`Filters are on.`}
        <button type="button" class="underline hover:text-foreground" onclick={onClearFilters}>{$t`Clear filters`}</button>
      </p>
    {:else if hiddenCount && onClearFilters && onShowAll}
      <p class="mt-1 text-sm"><HiddenByFilter {hiddenCount} {filtersActive} {onClearFilters} {onShowAll} /></p>
    {/if}
  {/if}
  </div>
  {@render children?.()}
</div>
