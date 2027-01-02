<script lang="ts">
  import {Button} from '$lib/components/ui/button';
  import {Icon} from '$lib/components/ui/icon';
  import {t} from 'svelte-i18n-lingui';
  import type {AddedWord, AddedWords} from './added-words.svelte';
  import {topicPicture} from './topics';

  /** The word that the next sound, photo or text belongs to. */
  const {word, words, playing, onPlay, canEnd = true}: {word: AddedWord; words: AddedWords; playing: boolean; onPlay: () => void; canEnd?: boolean} = $props();
  const complete = $derived(!!word.photoUrl && !!word.soundUrl);
</script>

<section class="bg-card flex flex-col items-center gap-3 rounded-xl border-2 p-4 shadow-sm" aria-label={$t`Current word`} data-testid="word-card" data-status={word.status}>
  {#if word.photoUrl}<img src={word.photoUrl} alt={$t`Photo of the word`} class="max-h-56 rounded-lg [@media(max-height:620px)]:max-h-28 object-contain" />{/if}
  {#if word.soundUrl}
    <Button size="icon" class="max-h-none max-w-none size-20 rounded-full" icon={playing ? 'i-mdi-pause' : 'i-mdi-volume-high'} iconProps={{class: 'size-10'}}
      title={playing ? $t`Pause` : $t`Play`} onclick={onPlay} />
  {/if}
  {#if word.word}
    <p class="max-w-full text-center text-2xl font-semibold wrap-break-word" dir="auto">{word.word}
      {#if word.gloss}<span class="text-muted-foreground block text-lg font-normal" dir="auto">{word.gloss}</span>{/if}
    </p>
  {/if}
  <div class="flex w-full items-center justify-between">
    <Button variant="ghost" size="icon" class="max-h-none max-w-none size-12" icon="i-mdi-delete" iconProps={{class: 'size-7'}} title={$t`Remove this word`} onclick={() => words.remove(word)} />
    <span class="flex items-center gap-1 text-3xl">
      {#if word.topic}<span aria-hidden="true">{topicPicture(word.topic.code)}</span>{/if}
      {#if word.status === 'saving'}
        <Icon icon="i-mdi-loading" class="text-muted-foreground size-7 animate-spin" aria-label={$t`Saving`} />
      {:else if word.status === 'failed'}
        <Icon icon="i-mdi-alert-circle" class="text-destructive size-7" aria-label={$t`Not saved`} />
        <Button variant="destructive" size="icon" class="max-h-none max-w-none size-12" icon="i-mdi-refresh" iconProps={{class: 'size-7'}} title={$t`Try again`} onclick={() => words.retry(word)} />
      {/if}
    </span>
    <!-- Only needed when the next sound or photo is another word -->
    <Button size="icon" class={['max-h-none max-w-none size-12 bg-green-700 text-white hover:bg-green-800', (complete || !canEnd) && 'invisible']} icon="i-mdi-check" iconProps={{class: 'size-7'}}
      title={$t`This word is done`} onclick={() => (words.current = undefined)} />
  </div>
</section>
