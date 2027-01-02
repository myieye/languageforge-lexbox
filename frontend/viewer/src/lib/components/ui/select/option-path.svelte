<script lang="ts">
  let {path}: {path: string[]} = $props();

  const SEPARATOR = ' › ';
</script>

{#if path.length}
  <span class="block text-xs text-muted-foreground">
    {#each path as name, i (i)}{#if i}{SEPARATOR}{/if}<bdi>{name}</bdi>{/each}
  </span>
{/if}
