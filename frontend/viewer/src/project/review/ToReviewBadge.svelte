<script lang="ts">
  import {Icon} from '$lib/components/ui/icon';
  import {Toggle} from '$lib/components/ui/toggle';
  import {resource} from 'runed';
  import {plural} from 'svelte-i18n-lingui';
  import {useProjectContext} from '$project/project-context.svelte';
  import {useProjectEventBus} from '$lib/services/event-bus';

  let {pressed = $bindable(false), search, gridifyFilter, matchDiacritics}: {
    pressed: boolean;
    search: string;
    gridifyFilter?: string;
    matchDiacritics: boolean;
  } = $props();

  const projectContext = useProjectContext();
  const projectEventBus = useProjectEventBus();

  // The number of words that the list has once this is pressed
  const count = resource(
    [() => projectContext.maybeApi, () => search, () => gridifyFilter, () => matchDiacritics],
    async ([api]) => api?.countEntries(search || undefined, {
      filter: gridifyFilter ? {gridifyFilter} : undefined,
      matchDiacritics,
      needsReview: true,
    }),
    {debounce: 500},
  );
  projectEventBus.onEntriesChanged(() => void count.refetch());
</script>

{#if count.current !== undefined || pressed}
  <Toggle
    bind:pressed
    variant="outline"
    size="sm"
    class="h-7 gap-1 rounded-full px-2 text-xs text-muted-foreground
           data-[state=on]:border-primary data-[state=on]:bg-primary/10 data-[state=on]:text-primary"
  >
    <Icon icon="i-mdi-check-circle-outline" class="size-3.5" />
    <span class="whitespace-nowrap">{$plural(count.current ?? 0, {one: '# to review', other: '# to review'})}</span>
  </Toggle>
{/if}
