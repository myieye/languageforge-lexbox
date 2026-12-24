<script lang="ts">
  import {Button} from '$lib/components/ui/button';
  import {ScrollArea} from '$lib/components/ui/scroll-area';
  import {Textarea} from '$lib/components/ui/textarea';
  import EntryEditor from '$lib/entry-editor/object-editors/EntryEditor.svelte';
  import type {IEntry} from '$lib/dotnet-types';
  import type {Snippet} from 'svelte';
  import {watch} from 'runed';
  import ItemLine from './ItemLine.svelte';
  import ReviewDiff from './ReviewDiff.svelte';
  import {itemWord, reviewLab, type LabItem} from './review-lab.svelte';

  const {entryId, onDecided, children}: {entryId: string; onDecided?: () => void; children: Snippet} = $props();

  const items = $derived(reviewLab.waitingOn(entryId));
  // my own first: that is what I'm looking at
  const item = $derived<LabItem | undefined>(items.find(i => i.author === reviewLab.me) ?? items[0]);
  const own = $derived(!!item && item.author === reviewLab.me);
  /** The newest answer to my own suggestion, once nothing of mine waits */
  const answered = $derived(items.some(i => i.author === reviewLab.me) ? undefined : reviewLab.mine.find(i => i.entryId === entryId && i.status !== 'waiting'));

  let mode = $state<'changes' | 'whole'>('changes');
  let declining = $state(false);
  let answer = $state('');
  let draft = $state<IEntry>();

  const comparison = $derived(item && reviewLab.comparison(item));
  const clash = $derived(!!item && reviewLab.hasClash(item));
  const needsFirst = $derived(item && reviewLab.needsFirst(item));
  const showDiff = $derived(!!item && (reviewLab.isManager || !own) && mode === 'changes');

  watch(() => item?.id, () => {
    mode = reviewLab.isManager ? 'changes' : 'whole';
    declining = false;
    answer = '';
  });
  watch(() => mode, () => {
    draft = comparison?.after && JSON.parse(JSON.stringify(comparison.after)) as IEntry;
  });

  function accept() {
    if (!item) return;
    reviewLab.accept(item);
    onDecided?.();
  }
  function decline() {
    if (!item) return;
    if (!declining) {
      declining = true;
      return;
    }
    reviewLab.decline(item, answer);
    onDecided?.();
  }
</script>

{#snippet modeSwitch()}
  <div class="flex shrink-0 rounded-md border p-0.5" role="group" aria-label="What to show">
    <Button variant={mode === 'changes' ? 'secondary' : 'ghost'} size="xs" class="h-7" aria-pressed={mode === 'changes'} onclick={() => mode = 'changes'}>Changes</Button>
    <Button variant={mode === 'whole' ? 'secondary' : 'ghost'} size="xs" class="h-7" aria-pressed={mode === 'whole'} onclick={() => mode = 'whole'}>Whole word</Button>
  </div>
{/snippet}

<div class="flex h-full min-h-0 flex-col">
  {#if item}
    <section class="mb-3 rounded-md border border-dashed bg-muted/40 px-3 py-2 max-md:mx-2" aria-label="Review">
      <div class="flex flex-wrap items-center justify-between gap-2">
        <div>
          <ItemLine {item} showStatus={own} />
          {#if items.length > 1}<p class="mt-1 text-xs text-muted-foreground">{items.length - 1} more waiting on this word</p>{/if}
        </div>
        {#if reviewLab.isManager || !own}
          {@render modeSwitch()}
        {:else}
          <Button variant="ghost" size="xs" onclick={() => reviewLab.withdraw(item)}>Withdraw</Button>
        {/if}
      </div>
      {#if item.note}<p class="mt-1 text-sm">“{item.note}”</p>{/if}
      {#if reviewLab.isManager && clash}
        <p class="mt-1 text-sm font-medium" role="alert">This word was changed after {item.author} wrote this. Below: how it is now, and what {item.author} wants.</p>
      {/if}
      {#if reviewLab.isManager && needsFirst}
        <p class="mt-1 text-sm font-medium">This belongs to a word that is waiting too. Approve “{itemWord(needsFirst)}” first.</p>
      {/if}
    </section>
  {/if}
  {#if answered}
    <section class="mb-3 rounded-md border bg-muted/40 px-3 py-2 max-md:mx-2">
      <ItemLine item={answered} showStatus />
      {#if answered.answer}<p class="mt-1 text-sm">{reviewLab.isManager ? '' : 'Manager: '}“{answered.answer}”</p>{/if}
    </section>
  {/if}

  <div class="min-h-0 grow">
    {#if item && showDiff}
      <ScrollArea class="h-full px-3">
        {#if comparison?.after}
          <ReviewDiff {...comparison} />
        {:else}
          <p>{item.author} suggests deleting this word. Switch to “Whole word” to see it.</p>
        {/if}
      </ScrollArea>
    {:else if item && reviewLab.isManager && item.kind === 'suggestion' && draft}
      <ScrollArea class="h-full px-3">
        <p class="mb-2 text-sm text-muted-foreground">You can improve the suggestion here before you approve it.</p>
        <EntryEditor bind:entry={draft} onchange={({entry}) => reviewLab.revise(item.id, $state.snapshot(entry))} />
      </ScrollArea>
    {:else}
      {@render children()}
    {/if}
  </div>

  {#if item && reviewLab.isManager}
    <footer class="border-t bg-background px-3 py-2">
      {#if declining}
        <label class="mb-2 block text-sm">
          Why? {item.author} will see this. You can leave it empty.
          <Textarea class="mt-1" rows={2} bind:value={answer} autofocus />
        </label>
      {/if}
      <div class="flex gap-2">
        {#if item.kind === 'live'}
          <Button class="max-md:flex-1" icon="i-mdi-check" onclick={accept}>Mark reviewed</Button>
        {:else if declining}
          <Button class="max-md:flex-1" variant="destructive" onclick={decline}>Decline</Button>
          <Button variant="ghost" onclick={() => declining = false}>Cancel</Button>
        {:else}
          <Button class="max-md:flex-1" icon="i-mdi-check" disabled={!!needsFirst} onclick={accept}>{clash ? 'Use suggestion' : 'Approve'}</Button>
          <Button class="max-md:flex-1" variant="outline" onclick={decline}>{clash ? 'Keep current' : 'Decline'}</Button>
        {/if}
      </div>
    </footer>
  {/if}
</div>
