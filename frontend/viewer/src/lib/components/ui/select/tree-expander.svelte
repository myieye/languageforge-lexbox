<script lang="ts">
  import {t} from 'svelte-i18n-lingui';
  import {cn} from '$lib/utils';
  import {Icon} from '../icon';
  import type {TreeRow} from './option-tree';

  let {row, label, onclick}: {row: TreeRow<unknown>; label: string; onclick: () => void} = $props();

  const SIZE = 'w-11 md:w-7 -my-1.5 -ms-2 shrink-0 self-stretch';
  const indent = $derived(`${(row.level - 1) * 0.75}rem`);
</script>

<span style:width={indent} class="-me-2 shrink-0"></span>
{#if row.expanded === undefined}
  <span class={SIZE}></span>
{:else}
  <!-- Not in the tab order: the arrow keys do the same, and focus stays in the filter -->
  <button
    type="button"
    tabindex="-1"
    class={cn(SIZE, 'flex items-center justify-center rounded-sm hover:bg-primary/10')}
    aria-label={row.expanded ? $t`Hide items below ${label}` : $t`Show items below ${label}`}
    onmousedown={(e) => e.preventDefault()}
    onclick={(e) => {
      e.stopPropagation();
      onclick();
    }}
  >
    <Icon
      icon="i-mdi-chevron-right"
      class={cn(
        'size-5 transition-transform motion-reduce:transition-none',
        row.expanded ? 'rotate-90' : 'rtl:rotate-180',
      )}
    />
  </button>
{/if}
