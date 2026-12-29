<script lang="ts">
  import {Button} from '$lib/components/ui/button';
  import {t} from 'svelte-i18n-lingui';
  import type {CollectedWord} from './word-collection.svelte';

  const {word, gloss, domainName, existing, onLink, onNew, onCancel}: {
    word: string,
    gloss?: string,
    domainName: string,
    existing: CollectedWord[],
    onLink: (word: CollectedWord) => void,
    onNew: () => void,
    onCancel: () => void,
  } = $props();
</script>

<!-- A typed word that is already in the dictionary. -->
<div class="border-primary/40 bg-primary/5 flex flex-col gap-2 rounded-lg border p-3" role="group" aria-label={$t`"${word}" is already in the dictionary. Is it one of these?`} data-testid="existing-words">
  <p class="font-medium">{$t`"${word}" is already in the dictionary. Is it one of these?`}</p>
  {#each existing.slice(0, 5) as match (match.senseId)}
    <Button variant="outline" class="h-auto min-h-11 justify-start text-start whitespace-normal" onclick={() => onLink(match)} icon="i-mdi-plus">
      <span><span class="font-medium">{match.word}</span> {match.gloss || $t`(no gloss)`} <span class="text-muted-foreground">– {$t`add to ${domainName}`}</span></span>
    </Button>
  {/each}
  <div class="flex flex-wrap gap-2">
    <Button variant="secondary" class="min-h-11" onclick={onNew}>{gloss ? $t`No, it means "${gloss}"` : $t`No, it's another word`}</Button>
    <Button variant="ghost" class="min-h-11" onclick={onCancel}>{$t`Leave it out`}</Button>
  </div>
</div>
