<script lang="ts">
  import {cn} from '$lib/utils';
  import {useViewService} from '$lib/views/view-service.svelte';
  import {pt} from '$lib/views/view-text';
  import type {Snippet} from 'svelte';
  import {t} from 'svelte-i18n-lingui';
  import type {HTMLAttributes} from 'svelte/elements';

  type Props = {
    type: 'sense' | 'example';
    index?: number;
    children?: Snippet;
  } & HTMLAttributes<HTMLDivElement>;

  let { type, index, children, class: className, ...restProps }: Props = $props();

  const viewService = useViewService();
</script>

{#if type === 'sense'}
  <div class={cn('col-span-full flex items-center gap-3 pb-2 border-b-2 border-rule-strong px-3 @2xl/editor:-ms-3 @2xl/editor:pe-0', className)} {...restProps}>
    <h2 class="flex items-baseline gap-3 font-bold">
      {#if index}<span class="text-2xl text-primary tabular-nums">{index}</span>{/if}
      <span>{pt($t`Sense`, $t`Meaning`, viewService.currentView)}</span>
    </h2>
    <span class="grow"></span>
    {@render children?.()}
  </div>
{:else if type === 'example'}
  <div class={cn('col-span-full flex items-center mb-2', className)} {...restProps}>
    <h3 class="text-muted-foreground">
      <span>{$t`Example`}</span>
      {#if index}<span>{index}</span>{/if}
    </h3>
    <hr class="grow mx-4" />
    {@render children?.()}
  </div>
{/if}
