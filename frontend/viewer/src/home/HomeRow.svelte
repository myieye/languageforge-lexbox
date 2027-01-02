<script lang="ts">
  import type {Snippet} from 'svelte';
  import type {HTMLAttributes} from 'svelte/elements';
  import type {IconClass} from '$lib/icon-class';
  import {Icon} from '$lib/components/ui/icon';
  import Anchor from '$lib/components/ui/anchor/anchor.svelte';
  import Loading from '$lib/components/Loading.svelte';
  import {cn} from '$lib/utils';

  interface Props extends Omit<HTMLAttributes<HTMLElement>, 'title' | 'onclick'> {
    title: string;
    /** Shown in brackets after the title when it differs */
    code?: string;
    subtitle?: string;
    icon?: Snippet | IconClass;
    /** What a click does, e.g. an arrow or "Download". Part of the row, so nothing in it can be clicked. */
    action?: Snippet;
    /** A button of its own beside the row */
    extra?: Snippet;
    href?: string;
    onclick?: (event: MouseEvent & {currentTarget: HTMLButtonElement}) => void;
    /** What is happening to the row, e.g. "Downloading...". It can't be clicked meanwhile. */
    busy?: string;
  }

  const {title, code, subtitle, icon, action, extra, href, onclick, busy, class: className, ...rest}: Props = $props();

  const mainClass = 'flex min-w-0 grow items-center gap-4 px-4 py-2 text-left outline-hidden';
</script>

{#snippet content()}
  <span class="contents" aria-hidden="true">
    {#if typeof icon === 'string'}
      <Icon {icon}/>
    {:else}
      {@render icon?.()}
    {/if}
  </span>
  <span class="flex min-w-0 grow flex-col">
    <span class="wrap-anywhere">
      {title}
      {#if code && code !== title}<span class="text-sm opacity-75">({code})</span>{/if}
    </span>
    {#if subtitle}<span class="text-sm text-muted-foreground">{subtitle}</span>{/if}
  </span>
  {#if busy}
    <span class="flex shrink-0 items-center gap-2 text-sm">{busy}<Loading/></span>
  {:else}
    {@render action?.()}
  {/if}
{/snippet}

<div class={cn(
  'mb-2 flex min-h-16 items-stretch rounded bg-muted shadow-sm',
  'has-focus-visible:ring-[3px] has-focus-visible:ring-ring/50',
  !busy && 'hover:bg-primary/15 hover:shadow-md dark:hover:bg-primary/25',
  className,
)}>
  {#if href && !busy}
    <Anchor {...rest} {href} class={mainClass}>{@render content()}</Anchor>
  {:else}
    <!-- aria-disabled rather than disabled: a disabled button would lose the focus -->
    <button {...rest} type="button" class={cn(mainClass, busy && 'cursor-default')} aria-disabled={!!busy}
            onclick={e => { if (!busy) onclick?.(e); }}>
      {@render content()}
    </button>
  {/if}
  {#if extra && !busy}
    <div class="flex shrink-0 items-center pr-4">{@render extra()}</div>
  {/if}
</div>
