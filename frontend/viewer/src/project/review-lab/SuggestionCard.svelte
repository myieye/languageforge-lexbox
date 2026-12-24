<script lang="ts">
  import Badge from '$lib/components/ui/badge/badge.svelte';
  import {FormatRelativeDate} from '$lib/components/ui/format';
  import DictionaryEntry from '$lib/components/dictionary/DictionaryEntry.svelte';
  import {cn} from '$lib/utils';
  import type {Snippet} from 'svelte';
  import ReviewDiff from './ReviewDiff.svelte';
  import {itemLabel, itemWord, reviewLab, type LabItem} from './review-lab.svelte';

  const {item, showStatus = false, class: className, children}: {
    item: LabItem; showStatus?: boolean; class?: string; children?: Snippet;
  } = $props();

  const status = {waiting: 'Waiting for review', approved: 'Approved', declined: 'Declined', reviewed: 'Reviewed'};
  const comparison = $derived(reviewLab.comparison(item));
  let open = $state(false);
</script>

<article class={cn('rounded-lg border bg-card p-4', className)}>
  <header class="mb-2 flex flex-wrap items-center gap-x-3 gap-y-1">
    <h3 class="text-xl font-semibold"><bdi>{itemWord(item)}</bdi></h3>
    <Badge variant="outline">{itemLabel(item)}</Badge>
    {#if showStatus}<Badge variant={item.status === 'waiting' ? 'outline' : 'secondary'}>{status[item.status]}</Badge>{/if}
    <FormatRelativeDate class="text-xs text-muted-foreground" date={item.date} maxUnits={1} />
  </header>
  {#if item.note}<p class="mb-2 text-sm">“{item.note}”</p>{/if}
  {#if item.status === 'waiting' && reviewLab.isManager && reviewLab.hasClash(item)}
    <p class="mb-2 text-sm font-medium" role="alert">This word was changed after {item.author} wrote this. Below: how it is now, and what {item.author} wants.</p>
  {/if}
  {#if !item.before && item.after}
    <!-- a new word has nothing to compare with, so show it as it would look -->
    <DictionaryEntry entry={item.after} class="mb-3 rounded bg-muted/60 p-3" />
  {:else if comparison.after}
    <ReviewDiff {...comparison} />
  {:else if comparison.before}
    <DictionaryEntry entry={comparison.before} class="mb-3 rounded border border-destructive/50 p-3 line-through" />
  {/if}
  {#if item.before && comparison.after}
    <button type="button" class="my-2 text-sm text-primary underline" aria-expanded={open} onclick={() => open = !open}>{open ? 'Hide' : 'Show'} the whole word</button>
    {#if open}<DictionaryEntry entry={comparison.after} class="mb-3 rounded bg-muted/60 p-3" />{/if}
  {/if}
  {@render children?.()}
</article>
