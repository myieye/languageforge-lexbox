<script lang="ts">
  import {t} from 'svelte-i18n-lingui';
  import {XButton} from '$lib/components/ui/button';
  import {Icon} from '$lib/components/ui/icon';
  import WhatsNewBadge from './WhatsNewBadge.svelte';
  import {whatsNew} from './whats-new.svelte';

  let {onOpen, onHide}: {onOpen: () => void; onHide: () => void} = $props();
</script>

{#if whatsNew.announce}
  <div class="flex items-center gap-1 rounded bg-primary/10 pr-1">
    <button
      class="flex grow min-w-0 min-h-11 items-center gap-4 rounded px-4 py-3 text-left hover:bg-primary/15 outline-hidden focus-visible:ring-[3px] focus-visible:ring-ring/50"
      onclick={onOpen}
    >
      <Icon icon="i-mdi-gift-outline" class="size-6" />
      <span class="flex min-w-0 grow flex-col">
        <span class="flex items-center gap-2 font-medium">{$t`What's new`} <WhatsNewBadge /></span>
        <span class="text-sm text-muted-foreground line-clamp-2">{$t(whatsNew.new[0].headline)}</span>
      </span>
    </button>
    <XButton
      size="icon"
      class="shrink-0 size-11 bg-transparent"
      aria-label={$t`Hide what's new`}
      onclick={() => {
        void whatsNew.markSeen();
        whatsNew.stopAnnouncing();
        onHide();
      }}
    />
  </div>
{/if}
