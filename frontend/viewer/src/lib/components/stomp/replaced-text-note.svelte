<script lang="ts">
  import {t} from 'svelte-i18n-lingui';
  import CopyButton from '$lib/components/ui/button/copy-button.svelte';

  const {text}: {text: string | undefined} = $props();
</script>

{#if text !== undefined}
  <div role="status" class="flex items-start gap-1 text-sm text-amber-700 dark:text-amber-300 @lg/editor:-col-end-1">
    {#if text}
      <p class="min-w-0 grow line-clamp-4 break-words">
        {$t`This was also changed somewhere else. Your text replaces "${text}"`}
      </p>
      <CopyButton
        {text}
        notify={false}
        variant="ghost"
        size="icon-xs"
        iconProps={{class: 'size-4'}}
        aria-label={$t`Copy`}
      />
    {:else}
      <p>{$t`This was cleared somewhere else. Your text is kept.`}</p>
    {/if}
  </div>
{/if}
