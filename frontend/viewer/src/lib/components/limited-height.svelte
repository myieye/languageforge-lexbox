<script lang="ts">
  import {Button} from '$lib/components/ui/button';
  import {cn} from '$lib/utils';
  import {tick, type Snippet} from 'svelte';
  import {t} from 'svelte-i18n-lingui';

  /** Cuts off long content, with a button to open it. */
  let {
    limitClass,
    expandedClass,
    children,
  }: {
    /** The largest height while closed */
    limitClass: string;
    expandedClass?: string;
    children: Snippet;
  } = $props();

  const id = $props.id();
  let expanded = $state(false);
  let shownHeight = $state(0);
  let contentHeight = $state(0);
  const isCutOff = $derived(!expanded && contentHeight > shownHeight + 1);

  let button = $state<HTMLElement | null>(null);

  async function toggle() {
    expanded = !expanded;
    if (expanded) return;
    // Until it's measured again, or the button would go and take the focus along
    shownHeight = 0;
    await tick();
    button?.scrollIntoView({block: 'nearest'});
  }
</script>

<div
  {id}
  bind:clientHeight={shownHeight}
  class={expanded ? expandedClass : cn('overflow-hidden', limitClass, isCutOff && 'mask-b-from-[calc(100%-3rem)]')}
>
  <div bind:offsetHeight={contentHeight}>
    {@render children()}
  </div>
</div>
{#if expanded || isCutOff}
  <Button
    bind:ref={button}
    variant="ghost"
    size="sm"
    class="w-full"
    aria-expanded={expanded}
    aria-controls={id}
    icon={expanded ? 'i-mdi-chevron-up' : 'i-mdi-chevron-down'}
    onclick={toggle}
  >
    {expanded ? $t`Show less` : $t`Show all`}
  </Button>
{/if}
