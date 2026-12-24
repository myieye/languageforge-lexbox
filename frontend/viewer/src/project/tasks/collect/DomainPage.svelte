<script lang="ts">
  import {IsMobile} from '$lib/hooks/is-mobile.svelte';
  import {Button} from '$lib/components/ui/button';
  import {Input} from '$lib/components/ui/input';
  import {Label} from '$lib/components/ui/label';
  import {onMount, untrack} from 'svelte';
  import {plural, t} from 'svelte-i18n-lingui';
  import {useDomainQuestions} from './domain-questions.svelte';
  import type {Domain, DomainNode, DomainTree} from './domain-tree';
  import {useCollectDrafts, type Draft} from './draft.svelte';
  import ExistingWords from './ExistingWords.svelte';
  import WordRow from './WordRow.svelte';
  import type {AddResult, CollectedWord, WordCollection} from './word-collection.svelte';

  const {node, tree, collection, name, onOpen, onOverview}: {
    node: DomainNode,
    tree: DomainTree,
    collection: WordCollection,
    name: (domain: Domain) => string,
    onOpen: (domain: Domain) => void,
    onOverview: () => void,
  } = $props();

  const domain = $derived(node.domain);
  const words = $derived(collection.words(domain.id));
  const next = $derived(tree.next(domain.id));
  const SHOWN = 50;
  let showAll = $state(false);

  const questions = useDomainQuestions();
  const domainQuestions = $derived(questions.of(domain.id));
  let question = $state(0);
  let allQuestions = $state(!IsMobile.value);

  const drafts = useCollectDrafts();
  const draft = untrack(() => drafts.read(node.domain.id));
  let word = $state(draft.word);
  let gloss = $state(draft.gloss);
  // Words that exist with another meaning wait in the list for an answer, so that nobody has to stop typing.
  let open = $state<Draft[]>(draft.open ?? []);
  $effect(() => drafts.write(domain.id, {word, gloss, open: $state.snapshot(open)}));

  let message = $state('');
  let undo = $state<() => void>();
  let wordInput = $state<HTMLElement | null>(null);
  let glossInput = $state<HTMLElement | null>(null);
  let heading = $state<HTMLElement>();

  // On a phone the keyboard would hide the new topic, so people read it first.
  onMount(() => IsMobile.value ? heading?.focus() : wordInput?.focus());

  function announce(result: Exclude<AddResult, {kind: 'ask'}>) {
    const text = result.word.word;
    undo = undefined;
    if (result.kind === 'already') message = $t`"${text}" is already in this topic.`;
    else if (result.kind === 'linked') message = $t`"${text}" was already in the dictionary. Added to this topic.`;
    else message = $t`Added "${text}".`;
  }

  function clear() {
    word = gloss = '';
    // Synchronous, so that the phone keeps its keyboard open.
    wordInput?.focus();
  }

  function add() {
    const typed = {word: word.trim(), gloss: gloss.trim()};
    if (!typed.word) return wordInput?.focus();
    const result = collection.add(domain, typed.word, typed.gloss);
    if (result.kind === 'ask') {
      if (!open.some((other) => other.word === typed.word && other.gloss === typed.gloss)) open = [typed, ...open];
      undo = undefined;
      message = $t`"${typed.word}" is already in the dictionary. Answer below when you like.`;
    } else announce(result);
    clear();
  }

  function answered(item: Draft) {
    open = open.filter((other) => other !== item);
  }

  function addAnyway(item: Draft) {
    const result = collection.add(domain, item.word, item.gloss, true);
    answered(item);
    if (result.kind !== 'ask') announce(result);
  }

  function link(item: Draft, existing: CollectedWord) {
    announce({kind: 'linked', word: collection.link(domain, existing)});
    answered(item);
  }

  function onkeydown(event: KeyboardEvent) {
    if (event.key !== 'Enter' || event.isComposing || event.keyCode === 229) return;
    event.preventDefault();
    if (event.currentTarget === wordInput && word.trim()) glossInput?.focus();
    else add();
  }

  function goTo(target: DomainNode) {
    if (word.trim()) add();
    onOpen(target.domain);
  }

  function remove(target: CollectedWord) {
    undo = collection.remove(domain, target);
    message = $t`Removed "${target.word}".`;
  }
</script>

<section class="flex max-w-2xl flex-col gap-4 pb-4" aria-labelledby="domain-heading">
  <header>
    <Button variant="link" class="text-muted-foreground h-auto min-h-6 px-0 text-start text-sm whitespace-normal" onclick={onOverview}>
      {tree.path(node).map(parent => name(parent.domain)).join(' › ') || $t`All topics`}
    </Button>
    <h2 id="domain-heading" tabindex="-1" bind:this={heading} class="text-xl font-semibold outline-none">
      <span class="text-muted-foreground font-normal tabular-nums">{domain.code}</span> {name(domain)}
    </h2>
  </header>

  {#if domainQuestions.length}
    <div class="bg-muted/50 rounded-lg p-3" id="domain-question">
      {#if allQuestions}
        <ul class="flex list-disc flex-col gap-1 ps-5">
          {#each domainQuestions as text, i (i)}<li>{text}</li>{/each}
        </ul>
      {:else}
        <p class="text-lg">{domainQuestions[question]}</p>
      {/if}
      {#if domainQuestions.length > 1}
        <div class="mt-1 flex items-center gap-1">
          {#if !allQuestions}
            <Button variant="ghost" size="icon" icon="i-mdi-chevron-left" iconProps={{class: 'rtl:rotate-180'}} aria-label={$t`Previous question`} disabled={question === 0} onclick={() => question--} />
            <span class="text-muted-foreground text-sm tabular-nums">{$t`${question + 1} of ${domainQuestions.length}`}</span>
            <Button variant="ghost" size="icon" icon="i-mdi-chevron-right" iconProps={{class: 'rtl:rotate-180'}} aria-label={$t`Next question`} disabled={question === domainQuestions.length - 1} onclick={() => question++} />
          {/if}
          <Button variant="ghost" size="sm" class="ms-auto min-h-10" onclick={() => allQuestions = !allQuestions}>{allQuestions ? $t`One question` : $t`All questions`}</Button>
        </div>
      {/if}
    </div>
  {/if}

  <div class="grid gap-3 sm:grid-cols-[1fr_1fr_auto] sm:items-end">
    <div class="flex flex-col gap-1">
      <Label for="collect-word">{$t`Word`} <span class="text-muted-foreground font-normal">{collection.wordWs.name}</span></Label>
      <Input id="collect-word" bind:ref={wordInput} bind:value={word} {onkeydown} enterkeyhint="next" dir="auto"
        autocapitalize="off" autocorrect="off" autocomplete="off" spellcheck={false} class="h-12 text-lg md:text-lg"
        aria-describedby={domainQuestions.length ? 'domain-question' : undefined} />
    </div>
    <div class="flex flex-col gap-1">
      <Label for="collect-gloss">{$t`Gloss`} <span class="text-muted-foreground font-normal">{collection.glossWs.name}</span></Label>
      <Input id="collect-gloss" bind:ref={glossInput} bind:value={gloss} {onkeydown} enterkeyhint="done" dir="auto" autocapitalize="off" autocomplete="off"
        class="h-12 text-lg md:text-lg" />
    </div>
    <Button class="h-12" icon="i-mdi-plus" onclick={() => add()}>{$t`Add`}</Button>
  </div>
  <div class="text-muted-foreground flex min-h-6 items-center gap-2 text-sm">
    <span role="status">{message}</span>
    {#if undo}<Button variant="link" class="h-auto min-h-6 px-0" onclick={() => { undo?.(); undo = undefined; message = ''; }}>{$t`Undo`}</Button>{/if}
  </div>

  {#each open as item (item.word + item.gloss)}
    <ExistingWords
      word={item.word}
      gloss={item.gloss}
      domainName={name(domain)}
      existing={collection.existing(item.word)}
      onLink={(existing) => link(item, existing)}
      onNew={() => addAnyway(item)}
      onCancel={() => answered(item)}
    />
  {/each}

  <div>
    <h3 class="text-muted-foreground mb-2 text-sm font-medium">
      {words.length ? $plural(words.length, {one: '# word in this topic', other: '# words in this topic'}) : $t`No words yet. What words do you know for this?`}
    </h3>
    {#if words.length}
      <ul class="divide-y rounded-lg border" data-testid="domain-words">
        {#each words.slice(0, showAll ? undefined : SHOWN) as item (item.senseId)}
          <WordRow {item} onRemove={() => remove(item)} onRetry={() => collection.retry(domain.id, item)} />
        {/each}
      </ul>
      {#if words.length > SHOWN && !showAll}<Button variant="ghost" class="w-full" onclick={() => showAll = true}>{$t`Show more`}</Button>{/if}
    {/if}
  </div>

  <!-- Sticky, so that it is in reach below a long list of words. -->
  {#if next}
    <Button variant="outline" class="bg-background h-auto [@media(min-height:600px)]:sticky [@media(min-height:600px)]:bottom-0 min-h-12 shrink-0 justify-between text-start whitespace-normal" onclick={() => goTo(next)}>
      <span>{$t`Next: ${next.domain.code} ${name(next.domain)}`}</span>
      <i class="i-mdi-arrow-right size-5 shrink-0 rtl:rotate-180"></i>
    </Button>
  {/if}
</section>
