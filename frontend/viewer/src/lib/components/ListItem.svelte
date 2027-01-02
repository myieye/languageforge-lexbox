<script lang="ts" module>
  import {cn} from '$lib/utils';
  import type {WithElementRef} from 'bits-ui';
  import type {HTMLButtonAttributes} from 'svelte/elements';
  import type {Snippet} from 'svelte';
  import type {IconClass} from '$lib/icon-class';

  export type ListItemProps = WithElementRef<HTMLButtonAttributes> & {
    selected?: boolean;
    skeleton?: boolean;
    loading?: boolean;
    icon?: Snippet | IconClass;
    actions?: Snippet;
    /** Another button, over the end of the item: it can't be in it, as the item is a button itself */
    beside?: Snippet;
  };
</script>

<script lang="ts">
  import {Icon} from '$lib/components/ui/icon';

  // Give the list around the items role="grid" and onkeydown={moveBetweenRows}, or the item role={undefined}: elsewhere a row has no name, so a screen reader says nothing
  let {
    class: className,
    ref = $bindable(null),
    children,
    icon = undefined,
    actions = undefined,
    beside = undefined,
    selected = false,
    skeleton = false,
    disabled = false,
    loading = false,
    ...restProps
  }: ListItemProps = $props();
  const isRow = $derived(!('role' in restProps));
</script>

{#snippet item()}
  <button
    aria-selected={isRow ? selected && !skeleton && !disabled : undefined}
    disabled={disabled || loading}
    data-skeleton={skeleton || undefined}
    tabindex={skeleton ? -1 : undefined}
    class={cn(
      'w-full max-w-full px-4 py-3 flex text-left overflow-hidden items-center gap-4',
      'bg-muted rounded outline-hidden shadow-sm hover:shadow-md hover:z-10',
      'focus-visible:ring-[3px] focus-visible:ring-ring/50',
      'border-l-5 border-l-transparent aria-selected:border-l-primary',
      'hover:bg-primary/15 aria-selected:bg-primary/15',
      'dark:hover:bg-primary/25 aria-selected:dark:bg-primary/25',
      'disabled:pointer-events-none disabled:contrast-[0.8]',
      'transition-transform active:press-wide',
      loading && 'animate-pulse',
      skeleton && 'cursor-default hover:bg-transparent pointer-events-none shadow-none',
      className,
    )}
    role="row"
    bind:this={ref}
    {...restProps}
  >
    <div role={isRow ? 'gridcell' : undefined} class="contents">
      {#if typeof icon === 'string'}
        <Icon {icon} class="size-6" />
      {:else}
        {@render icon?.()}
      {/if}
      <!-- min-w-0: let long unbreakable content wrap rather than stretch the item past its container. -->
      <div class="flex min-w-0 grow flex-col">
        {@render children?.()}
      </div>
      {@render actions?.()}
    </div>
  </button>
{/snippet}

{#if beside}
  <div class="relative">
    {@render item()}
    {@render beside()}
  </div>
{:else}
  {@render item()}
{/if}
