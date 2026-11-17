<script lang="ts">
  import {cn} from '$lib/utils';
  import type {WithElementRef} from 'bits-ui';
  import type {HTMLAttributes} from 'svelte/elements';

  type FieldBodyProps = WithElementRef<HTMLAttributes<HTMLDivElement>> & {
    subGrid?: boolean;
  };

  const {class: className, children, subGrid = false, ref = $bindable(null), ...restProps}: FieldBodyProps = $props();
</script>

<div
  class={cn(
    'grid grid-cols-1 col-span-full @2xl/editor:col-end-4',
    subGrid ? 'grid-cols-subgrid @2xl/editor:col-start-2' : 'grid-cols-1 @2xl/editor:col-start-3',
    className,
  )}
  {...restProps}
>
  {@render children?.()}
</div>
