<script lang="ts">
  import {Button} from '$lib/components/ui/button';
  import {Icon} from '$lib/components/ui/icon';
  import {Textarea} from '$lib/components/ui/textarea';
  import {SidebarTrigger} from '$lib/components/ui/sidebar';
  import {SvelteMap} from 'svelte/reactivity';
  import {watch} from 'runed';
  import SuggestionCard from './SuggestionCard.svelte';
  import {itemWord, reviewLab, type LabItem} from './review-lab.svelte';

  type Choice = {accept: boolean; answer: string};
  /** Nothing happens to the dictionary until these are sent. */
  const choices = new SvelteMap<string, Choice>();

  let person = $state<string>();
  let undoAll = $state.raw<{count: number; undo: () => void}>();

  watch(() => reviewLab.role, () => {
    choices.clear();
    person = undefined;
    undoAll = undefined;
  });

  const people = $derived([...new Set(reviewLab.waiting.map(i => i.author))]);
  const shown = $derived(people.filter(name => !person || name === person));
  const approved = $derived(reviewLab.waiting.filter(i => choices.get(i.id)?.accept).length);
  const declined = $derived(choices.size - approved);

  function choose(item: LabItem, accept: boolean) {
    if (choices.get(item.id)?.accept === accept) choices.delete(item.id);
    else choices.set(item.id, {accept, answer: choices.get(item.id)?.answer ?? ''});
  }

  /** What this belongs to waits too, and isn't approved on this page. */
  function blockedBy(item: LabItem): LabItem | undefined {
    const first = reviewLab.needsFirst(item);
    return first && !choices.get(first.id)?.accept ? first : undefined;
  }

  function send() {
    const undos: (() => void)[] = [];
    // oldest first, so a new word is there before what was added to it
    for (const item of reviewLab.waiting) {
      const choice = choices.get(item.id);
      if (!choice || (choice.accept && blockedBy(item))) continue;
      if (choice.accept) reviewLab.accept(item);
      else reviewLab.decline(item, choice.answer);
      const undo = reviewLab.lastDecision?.undo;
      if (undo) undos.unshift(undo);
    }
    choices.clear();
    undoAll = {
      count: undos.length,
      undo: () => {
        undos.forEach(undo => undo());
        undoAll = undefined;
      },
    };
  }
</script>

<div class="flex h-full min-h-0 flex-col">
  <header class="flex items-center gap-2 px-4 pt-3">
    <SidebarTrigger icon="i-mdi-menu" class="aspect-square p-0" size="xs" />
    <h1 class="text-2xl font-semibold">{reviewLab.isManager ? 'Review' : 'My suggestions'}</h1>
  </header>

  {#if reviewLab.isManager}
    <nav class="flex shrink-0 gap-2 overflow-x-auto px-4 py-3" aria-label="Whose changes">
      <Button size="xs" variant={person ? 'outline' : 'secondary'} aria-pressed={!person} onclick={() => person = undefined}>Everyone ({reviewLab.waiting.length})</Button>
      {#each people as name (name)}
        <Button size="xs" variant={person === name ? 'secondary' : 'outline'} aria-pressed={person === name} onclick={() => person = name}>
          {name} ({reviewLab.waiting.filter(i => i.author === name).length})
        </Button>
      {/each}
    </nav>
    <div role="status">
      {#if undoAll}
        <div class="mx-4 mb-2 flex items-center gap-2 rounded-md bg-muted px-3 py-1 text-sm">
          <Icon icon="i-mdi-check" class="size-4" />
          <span class="flex-1">{undoAll.count} {undoAll.count === 1 ? 'decision' : 'decisions'} sent.</span>
          <Button variant="link" size="xs" class="px-1" onclick={undoAll.undo}>Undo all</Button>
        </div>
      {/if}
    </div>
    <div class="min-h-0 grow overflow-y-auto px-4 pb-6">
      <div class="mx-auto max-w-3xl">
        {#each shown as name (name)}
          <section class="mb-6">
            <h2 class="mb-2 text-lg font-medium">{name}</h2>
            <ul class="space-y-4">
              {#each reviewLab.waiting.filter(i => i.author === name) as item (item.id)}
                {@const choice = choices.get(item.id)}
                {@const blocked = blockedBy(item)}
                <li>
                  <SuggestionCard {item} class={choice ? (choice.accept ? 'border-s-4 border-s-emerald-500' : 'border-s-4 border-s-destructive') : ''}>
                    {#if blocked}
                      <p class="mb-2 text-sm font-medium">Added to “{itemWord(blocked)}”, which is waiting too. Approve that first ({blocked.author}).</p>
                    {/if}
                    {#if choice && !choice.accept}
                      <label class="mb-2 block text-sm">
                        Why? {item.author} will see this. You can leave it empty.
                        <Textarea class="mt-1" rows={2} bind:value={() => choice.answer, (answer) => choices.set(item.id, {accept: false, answer})} />
                      </label>
                    {/if}
                    <div class="flex gap-2">
                      <Button size="sm" class="max-md:flex-1" variant={choice?.accept ? 'default' : 'outline'} aria-pressed={!!choice?.accept}
                        icon={choice?.accept ? 'i-mdi-check' : undefined} disabled={!!blocked} onclick={() => choose(item, true)}>
                        {item.kind === 'live' ? 'Looks good' : reviewLab.hasClash(item) ? 'Use suggestion' : 'Approve'}
                      </Button>
                      {#if item.kind === 'suggestion'}
                        <Button size="sm" class="max-md:flex-1" variant={choice && !choice.accept ? 'destructive' : 'outline'} aria-pressed={!!choice && !choice.accept}
                          icon={choice && !choice.accept ? 'i-mdi-close' : undefined} onclick={() => choose(item, false)}>
                          {reviewLab.hasClash(item) ? 'Keep current' : 'Decline'}
                        </Button>
                      {/if}
                    </div>
                  </SuggestionCard>
                </li>
              {/each}
            </ul>
          </section>
        {:else}
          <p class="py-16 text-center text-muted-foreground">Everything is reviewed</p>
        {/each}
      </div>
    </div>
    {#if choices.size}
      <footer class="flex flex-wrap items-center justify-between gap-2 border-t px-4 py-3">
        <span class="text-sm">{approved} approved, {declined} declined. Not sent yet.</span>
        <Button class="max-md:w-full" onclick={send}>Send {choices.size} {choices.size === 1 ? 'decision' : 'decisions'}</Button>
      </footer>
    {/if}
  {:else}
    <div class="min-h-0 grow overflow-y-auto px-4 py-3">
      <ul class="mx-auto max-w-3xl space-y-4">
        {#each reviewLab.mine as item (item.id)}
          <li>
            <SuggestionCard {item} showStatus>
              {#if item.answer}<p class="mb-2 text-sm">Manager: “{item.answer}”</p>{/if}
              {#if item.status === 'waiting'}
                <Button size="sm" variant="ghost" onclick={() => reviewLab.withdraw(item)}>Withdraw</Button>
              {/if}
            </SuggestionCard>
          </li>
        {:else}
          <p class="py-16 text-center text-muted-foreground">You haven’t suggested anything yet. Open a word and press “Suggest a change”.</p>
        {/each}
      </ul>
    </div>
  {/if}
</div>
