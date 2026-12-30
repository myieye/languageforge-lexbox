<script lang="ts">
  import {Button} from '$lib/components/ui/button/index.js';
  import {cn} from '$lib/utils.js';
  import type {ComponentProps} from 'svelte';
  import {Icon} from '../icon';
  import {useSidebar} from './context.svelte.js';
  import type {IconClass} from '$lib/icon-class';
  import type {IconProps} from '../icon/icon.svelte';
  import {t} from 'svelte-i18n-lingui';
  import {whatsNew} from '$lib/whats-new/whats-new.svelte';

  let {
    ref = $bindable(null),
    class: className,
    icon = 'i-mdi-dock-left',
    onclick,
    iconProps = undefined,
    ...restProps
  }: ComponentProps<typeof Button> & {
    onclick?: (e: MouseEvent) => void;
    icon?: IconClass;
    iconProps?: Partial<IconProps>;
  } = $props();

  const sidebar = useSidebar();
  // The hidden sidebar has something new
  const showDot = $derived(whatsNew.announce && (sidebar.isOverlay || !sidebar.open));
</script>

<Button
  data-sidebar="trigger"
  data-slot="sidebar-trigger"
  variant="ghost"
  size="icon"
  class={cn('relative size-7', className)}
  type="button"
  onclick={(e) => {
    onclick?.(e);
    sidebar.toggle();
  }}
  {...restProps}
>
  <Icon {icon} {...iconProps} />
  {#if showDot}
    <span class="absolute top-1.5 right-1.5 size-2 rounded-full bg-primary" aria-hidden="true"></span>
  {/if}
  <span class="sr-only">{showDot ? $t`Toggle sidebar, what's new` : $t`Toggle sidebar`}</span>
</Button>
