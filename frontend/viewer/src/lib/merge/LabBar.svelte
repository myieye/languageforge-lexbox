<script lang="ts">
  const {items}: {items: {label: string; open: () => void}[]} = $props();
</script>

<nav aria-label="Examples" class="flex items-center gap-1 overflow-x-auto border-b bg-muted px-2 py-1 text-sm whitespace-nowrap">
  <span class="px-1 text-muted-foreground">Try:</span>
  {#each items as {label, open} (label)}
    <button type="button" class="min-h-9 shrink-0 rounded px-2.5 underline-offset-4 outline-none hover:underline focus-visible:ring-[3px] focus-visible:ring-ring/50" onclick={open}>{label}</button>
  {/each}
</nav>
