<script lang="ts">
  import {Button} from '$lib/components/ui/button';
  import {Icon} from '$lib/components/ui/icon';
  import type {IEntry} from '$lib/dotnet-types';
  import SuggestDialog from './SuggestDialog.svelte';
  import SuggestionCard from './SuggestionCard.svelte';
  import {reviewLab} from './review-lab.svelte';

  const {entry}: {entry: IEntry} = $props();

  const items = $derived(reviewLab.waitingOn(entry.id).filter(i => i.kind === 'suggestion'));
  const mine = $derived(items.some(i => i.author === reviewLab.me));
  let open = $state(false);
  let dialogOpen = $state(false);
</script>

{#if reviewLab.needsApproval || items.length}
  <div class="mb-3 flex flex-wrap items-center gap-2 px-2">
    {#if items.length}
      <Button variant="outline" size="sm" class="border-dashed" aria-expanded={open} onclick={() => open = !open}>
        {items.length} {items.length === 1 ? 'suggestion' : 'suggestions'}
        <Icon icon={open ? 'i-mdi-chevron-up' : 'i-mdi-chevron-down'} class="size-4" />
      </Button>
    {/if}
    {#if reviewLab.needsApproval}
      <Button size="sm" icon="i-mdi-pencil-outline" onclick={() => dialogOpen = true}>{mine ? 'Change my suggestion' : 'Suggest a change'}</Button>
      <SuggestDialog bind:open={dialogOpen} {entry} />
    {/if}
  </div>
  {#if open}
    <div class="mb-3 max-h-[45vh] space-y-3 overflow-y-auto px-2">
      {#each items as item (item.id)}<SuggestionCard {item}><p class="mt-2 text-sm text-muted-foreground">{item.author === reviewLab.me ? 'You' : item.author}</p></SuggestionCard>{/each}
    </div>
  {/if}
{/if}
