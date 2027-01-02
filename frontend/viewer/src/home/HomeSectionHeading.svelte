<script lang="ts">
  import type {Snippet} from 'svelte';

  /** Without a title (not known yet) a placeholder keeps its place */
  const {title, children}: {title: string | undefined; children?: Snippet} = $props();
</script>

<div class="mb-2 flex min-h-10 flex-wrap items-end gap-2 pr-2 md:pr-0">
  {#if title}
    <h2 class="mx-2 grow text-sm text-muted-foreground">{title}</h2>
  {:else}
    <div class="mx-2 my-1 h-3 w-28 rounded-full bg-foreground/10"></div>
  {/if}
  {@render children?.()}
</div>
