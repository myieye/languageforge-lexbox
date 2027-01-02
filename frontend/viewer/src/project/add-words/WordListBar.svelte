<script lang="ts">
  import {Button} from '$lib/components/ui/button';
  import {formatNumber} from '$lib/components/ui/format';
  import {Progress} from '$lib/components/ui/progress';
  import {t} from 'svelte-i18n-lingui';
  import type {WordList} from './word-list.svelte';

  /** In place of the topics while a list is open */
  const {list, onOptions, onClose}: {list: WordList; onOptions: () => void; onClose: () => void} = $props();
  const total = $derived(list.prompts.length);
</script>

<button type="button" class="flex h-14 min-w-0 grow flex-col justify-center gap-1 rounded-lg px-2" title={$t`Another list of meanings`} aria-label={$t`Another list of meanings`} onclick={onOptions}>
  <span class="text-muted-foreground text-sm">{formatNumber(Math.min(list.index + 1, total))} / {formatNumber(total)}</span>
  <Progress value={list.index} max={total} aria-hidden="true" />
</button>
<Button variant="ghost" size="icon" class="max-h-none max-w-none size-12 shrink-0" icon="i-mdi-close" iconProps={{class: 'size-7'}} title={$t`Close the list of meanings`} onclick={onClose} />
