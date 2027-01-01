<script lang="ts">
  import {Button} from '$lib/components/ui/button';
  import {formatNumber} from '$lib/components/ui/format';
  import {Icon} from '$lib/components/ui/icon';
  import {t} from 'svelte-i18n-lingui';
  import type {WordList} from './word-list.svelte';

  const {list, inert, onNext, onBack}: {list: WordList; inert: boolean; onNext: () => void; onBack: () => void} = $props();
  const prompt = $derived(list.prompts[list.index]);
  const unanswered = $derived(list.atEnd ? list.unanswered : 0);

  /** Keeps the cursor in the text field, and so the keyboard of a phone open */
  function keepFocus(event: MouseEvent) {
    if (document.activeElement instanceof HTMLInputElement) event.preventDefault();
  }
</script>

<div class="flex items-center gap-1 border-b px-2 pb-2" data-testid="prompt-bar" {inert}>
  <Button variant="ghost" size="icon" class="max-h-none max-w-none size-12 shrink-0" icon="i-mdi-arrow-left" iconProps={{class: 'size-8 rtl:rotate-180'}}
    title={$t`Back`} disabled={!list.index} onmousedown={keepFocus} onclick={onBack} />
  <div class="min-w-0 grow text-center" role="status">
    {#if list.atEnd}
      <Icon icon="i-mdi-check-circle" class="size-14 text-green-700 dark:text-green-500" aria-label={$t`This is the end of the list`} />
    {:else}
      <p class={['max-h-24 overflow-y-auto font-semibold wrap-break-word', prompt.length > 30 ? 'text-lg leading-6' : 'text-2xl']} dir="auto" lang={list.language} data-testid="prompt">{prompt}</p>
    {/if}
  </div>
  {#if !list.atEnd}
    <Button variant={list.answered ? 'default' : 'outline'} size="icon" class={['max-h-none max-w-none size-14 shrink-0', list.answered && 'bg-green-700 text-white hover:bg-green-800']}
      icon="i-mdi-arrow-right-bold" iconProps={{class: 'size-8 rtl:rotate-180'}} title={$t`Next`} onmousedown={keepFocus} onclick={onNext} />
  {:else if unanswered}
    <Button variant="outline" class="h-14 shrink-0 text-lg" icon="i-mdi-restart" title={$t`Go through the meanings without a word`} aria-label={$t`Go through the meanings without a word`} onclick={() => list.startAgain()}>
      {formatNumber(unanswered)}
    </Button>
  {/if}
</div>
