<script lang="ts">
  import {cn} from '$lib/utils';
  import {useViewService} from '$lib/views/view-service.svelte';
  import {pt} from '$lib/views/view-text';
  import type {Snippet} from 'svelte';
  import {t} from 'svelte-i18n-lingui';
  import type {HTMLAttributes} from 'svelte/elements';

  type Props = {
    type: 'sense' | 'example';
    /** a sense's number can be like 1.2 */
    index?: number | string;
    headingId?: string;
    children?: Snippet;
  } & HTMLAttributes<HTMLDivElement>;

  let { type, index, headingId, children, class: className, ...restProps }: Props = $props();

  const viewService = useViewService();
</script>

{#if type === 'sense'}
  <div class={cn('col-span-full flex items-center py-2 mb-1', className)} {...restProps}>
    <!-- can get the focus when the object above it is deleted -->
    <h2 id={headingId} class="text-lg text-muted-foreground" tabindex="-1">
      <span>{pt($t`Sense`, $t`Meaning`, viewService.currentView)}</span>
      {#if index}<span>{index}</span>{/if}
    </h2>
    <hr class="grow border-t-2 mx-4" />
    {@render children?.()}
  </div>
{:else if type === 'example'}
  <div class={cn('col-span-full flex items-center mb-2', className)} {...restProps}>
    <h3 id={headingId} class="text-muted-foreground" tabindex="-1">
      <span>{$t`Example`}</span>
      {#if index}<span>{index}</span>{/if}
    </h3>
    <hr class="grow mx-4" />
    {@render children?.()}
  </div>
{/if}
