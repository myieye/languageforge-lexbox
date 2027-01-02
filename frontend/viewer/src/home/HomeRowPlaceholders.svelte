<!-- Takes the place of two HomeRows from the start, but only shows when loading takes a while -->
<div aria-hidden="true" class="animate-in fade-in delay-400 fill-mode-backwards" data-testid="home-placeholders">
  {#each [1, 2] as row (row)}
    <div class="mb-2 flex min-h-16 items-center gap-4 rounded bg-muted px-4 shadow-sm">
      <div class="size-6 rounded bg-foreground/10"></div>
      <div class="space-y-2">
        <div class="h-3 w-40 rounded-full bg-foreground/10"></div>
        <div class="h-2.5 w-24 rounded-full bg-foreground/10"></div>
      </div>
    </div>
  {/each}
</div>
