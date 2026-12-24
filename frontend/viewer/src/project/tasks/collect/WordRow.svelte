<script lang="ts">
  import {Button} from '$lib/components/ui/button';
  import {t} from 'svelte-i18n-lingui';
  import type {CollectedWord} from './word-collection.svelte';

  const {item, onRemove, onRetry}: {item: CollectedWord, onRemove: () => void, onRetry: () => void} = $props();
</script>

<li class="flex min-h-12 items-center gap-2 ps-3 pe-1 {item.own ? 'bg-primary/5' : ''}">
  <span class="min-w-0 grow py-2" dir="auto">
    <span class="font-medium">{item.word}</span>
    <span class="text-muted-foreground">{item.gloss || $t`(no gloss)`}</span>
  </span>
  {#if item.state === 'failed'}
    <span class="text-destructive text-sm">{$t`Not saved`}</span>
    <Button variant="outline" size="sm" class="min-h-10" onclick={onRetry}>{$t`Try again`}</Button>
  {:else if item.own}
    <Button variant="ghost" size="icon" icon="i-mdi-close" aria-label={$t`Remove ${item.word}`} onclick={onRemove} />
  {/if}
</li>
