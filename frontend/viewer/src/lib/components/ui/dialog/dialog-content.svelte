<script lang="ts">
  import {cn, type WithoutChildrenOrChild} from '$lib/utils.js';
  import {focusUnlessInside} from '$lib/utils/open-focus';
  import DialogPortal from './dialog-portal.svelte';
  import {Dialog as DialogPrimitive} from 'bits-ui';
  import type {Snippet} from 'svelte';
  import * as Dialog from './index.js';
  import {XButton} from '../button';
  import type {ComponentProps} from 'svelte';

  let {
    ref = $bindable(null),
    onOpenAutoFocus,
    class: className,
    portalProps,
    children,
    hideClose = false,
    ...restProps
  }: WithoutChildrenOrChild<DialogPrimitive.ContentProps> & {
    portalProps?: WithoutChildrenOrChild<ComponentProps<typeof DialogPortal>>;
    children: Snippet;
    hideClose?: boolean;
  } = $props();
</script>

<DialogPortal {...portalProps}>
  <Dialog.Overlay />
  <DialogPrimitive.Content
    bind:ref
    data-slot="dialog-content"
    {...restProps}
    onOpenAutoFocus={focusUnlessInside(() => ref, onOpenAutoFocus)}
    class={cn(
      'bg-background data-[state=open]:animate-in data-[state=closed]:animate-out data-[state=closed]:fade-out-0 data-[state=open]:fade-in-0 data-[state=closed]:zoom-out-95 data-[state=open]:zoom-in-95 fixed top-[50%] left-[50%] z-50 grid grid-cols-[minmax(0,1fr)] translate-x-[-50%] translate-y-[-50%] gap-4 border p-6 shadow-lg duration-200 sm:rounded-lg',
      'max-sm:min-h-full min-w-full max-h-full max-w-full sm:min-w-[min(calc(100%-32px),50rem)] sm:max-h-[calc(100%-16px)] sm:max-w-[calc(100%-32px)]',
      // Browsers don't cut the scrollbar at rounded corners
      'overflow-y-auto sm:[clip-path:inset(0_round_var(--radius-lg))]',
      className,
    )}
  >
    {@render children?.()}
    {#if !hideClose}
      <DialogPrimitive.Close class="absolute inset-e-4 top-4">
        {#snippet child({props})}
          <XButton {...props} />
        {/snippet}
      </DialogPrimitive.Close>
    {/if}
  </DialogPrimitive.Content>
</DialogPortal>
