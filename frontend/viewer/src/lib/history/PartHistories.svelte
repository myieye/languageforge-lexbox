<script lang="ts">
  import {moveBetweenRows} from '$lib/utils/move-between-rows';
  import * as Dialog from '$lib/components/ui/dialog';
  import {Button} from '$lib/components/ui/button';
  import ListItem from '$lib/components/ListItem.svelte';
  import {pt} from '$lib/views/view-text';
  import {useViewService} from '$lib/views/view-service.svelte';
  import {t} from 'svelte-i18n-lingui';
  import type {HistoryPart} from './history-parts';

  /** The meanings and examples of a word, each with a history of its own */
  const {parts, onselect, onback}: {
    parts: HistoryPart[];
    onselect: (part: HistoryPart) => void;
    onback: () => void;
  } = $props();

  const viewService = useViewService();

  const deleted = $derived(parts.filter(p => p.isDeleted));

  let title = $state<HTMLElement | null>(null);
  $effect(() => title?.focus());
</script>

{#snippet row(part: HistoryPart, className?: string)}
  <ListItem class={className} onclick={() => onselect(part)}>
    <span class="wrap-break-word">
      <span class="text-muted-foreground">{part.label}</span>
      <bdi class="ms-1 font-medium">{part.text || (part.isExample ? $t`Untitled` : $t`No gloss`)}</bdi>
    </span>
  </ListItem>
{/snippet}

<Dialog.DialogHeader>
  <Dialog.DialogTitle bind:ref={title} tabindex={-1} class="outline-hidden pe-6">
    {pt($t`History of senses and examples`, $t`History of meanings and examples`, viewService.currentView)}
  </Dialog.DialogTitle>
</Dialog.DialogHeader>
<div class="grow overflow-auto space-y-2 p-0.5">
  <!-- svelte-ignore a11y_interactive_supports_focus -->
  <div class="space-y-2" role="grid" onkeydown={moveBetweenRows} aria-label={$t`History`}>
    {#each parts.filter(p => !p.isDeleted) as part (part.id)}
      {@render row(part, part.isExample ? 'ms-6 w-[calc(100%-1.5rem)] max-w-none' : undefined)}
    {/each}
  </div>
  {#if deleted.length}
    <h3 class="pt-2 font-medium">{$t`Deleted`}</h3>
    <!-- svelte-ignore a11y_interactive_supports_focus -->
    <div class="space-y-2" role="grid" onkeydown={moveBetweenRows} aria-label={$t`Deleted`}>
      {#each deleted as part (part.id)}
        {@render row(part)}
      {/each}
    </div>
  {/if}
</div>
<Dialog.DialogFooter class="max-sm:items-stretch">
  <Button variant="secondary" icon="i-mdi-arrow-left" onclick={onback}>{$t`Back`}</Button>
</Dialog.DialogFooter>
