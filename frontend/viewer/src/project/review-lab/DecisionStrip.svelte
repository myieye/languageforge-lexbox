<script lang="ts">
  import {Button} from '$lib/components/ui/button';
  import {Icon} from '$lib/components/ui/icon';
  import {itemWord, reviewLab} from './review-lab.svelte';

  const decision = $derived(reviewLab.lastDecision);
  const done = $derived(decision?.item.status);
</script>

<!-- Stays until the next decision, unlike a toast -->
<div role="status">
  {#if decision && reviewLab.isManager}
    <div class="mb-2 flex items-center gap-2 rounded-md bg-muted px-3 py-1 text-sm">
      <Icon icon={done === 'declined' ? 'i-mdi-close' : 'i-mdi-check'} class="size-4 shrink-0" />
      <span class="min-w-0 flex-1 truncate"><bdi class="font-medium">{itemWord(decision.item)}</bdi> {done}.
        {reviewLab.waiting.length ? `${reviewLab.waiting.length} left.` : 'Everything is reviewed.'}</span>
      <Button variant="link" size="xs" class="px-1" onclick={decision.undo}>Undo</Button>
    </div>
  {/if}
</div>
