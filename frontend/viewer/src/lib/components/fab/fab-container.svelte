<script lang="ts">
  import {openNotifications} from '$lib/notifications/notification-offset.svelte';
  import {cn} from '$lib/utils';
  import type {Snippet} from 'svelte';
  import type {HTMLAttributes} from 'svelte/elements';

  type Props = HTMLAttributes<HTMLElement> & {
    children?: Snippet;
  };

  const {children, class: className}: Props = $props();
</script>

<!-- On a phone, messages are as wide as the screen -->
<div
  style:--notifications="{openNotifications.height}px"
  class={cn(
    'absolute bottom-[calc(1rem+var(--notifications))] right-4 transition-[bottom] motion-reduce:transition-none md:bottom-6 md:right-6 flex flex-col items-end z-10 gap-4',
    className,
  )}
>
  {@render children?.()}
</div>
