<script lang="ts">
  import {cn} from '$lib/utils';
  import type {WithElementRef} from 'bits-ui';
  import type {HTMLAttributes} from 'svelte/elements';

  type EditorGridProps = WithElementRef<HTMLAttributes<HTMLDivElement>>;

  let {class: className, children, ref = $bindable(null), ...restProps}: EditorGridProps = $props();
</script>

<div
  class={cn(
    'grid gap-x-3 gap-y-4',
    '            grid-cols-[fit-content(70px)_1fr]',
    ' @lg/editor:grid-cols-[fit-content(70px)_1fr]',
    '@2xl/editor:grid-cols-[140px_minmax(52px,max-content)_1fr] @2xl/editor:gap-x-0',
    className,
  )}
  {...restProps}
  bind:this={ref}
>
  {@render children?.()}
</div>
