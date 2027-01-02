<script lang="ts">
  import CopyButton from '$lib/components/ui/button/copy-button.svelte';
  import {cn} from '$lib/utils';
  import {t} from 'svelte-i18n-lingui';

  /** Empty if it was cleared */
  const {text, class: className}: {text: string | undefined; class?: string} = $props();
</script>

{#if text !== undefined}
  <div class="flex items-start gap-1 text-sm text-amber-700 dark:text-amber-300 @lg/editor:-col-end-1">
    {#if text}
      <p class={cn('min-w-0 grow break-words', className)}>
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
