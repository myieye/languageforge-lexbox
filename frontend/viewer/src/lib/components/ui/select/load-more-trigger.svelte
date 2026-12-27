<script lang="ts">
  import {useIntersectionObserver} from 'runed';
  import {useKeepHighlight} from './keep-highlight.svelte';

  /**
   * Option rows are slow to mount (hundreds of ms per 100 on a phone), so long selects render a page at a time and
   * put this after the last rendered row to load the next page once it scrolls near view.
   */
  let {
    root,
    rendered,
    highlighted = $bindable(),
    onLoadMore,
  }: {root: HTMLElement | null; rendered: number; highlighted: string; onLoadMore: () => void} = $props();

  let element = $state<HTMLElement | null>(null);

  const keepHighlight = useKeepHighlight(
    () => root,
    () => highlighted,
    (value) => (highlighted = value),
  );

  // The margin also loads when arrowing down to the last row.
  useIntersectionObserver(
    () => element,
    (entries) => {
      if (entries.some((entry) => entry.isIntersecting)) keepHighlight(onLoadMore);
    },
    {root: () => root, rootMargin: '0px 0px 150px 0px'},
  );
</script>

<!-- A new element per page gets a fresh observer, which reports right away if it's still in view -->
{#key rendered}
  <div bind:this={element} aria-hidden="true" class="h-px"></div>
{/key}
