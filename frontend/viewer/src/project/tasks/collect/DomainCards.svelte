<script lang="ts">
  import {Button} from '$lib/components/ui/button';
  import {Icon} from '$lib/components/ui/icon';
  import {Input} from '$lib/components/ui/input';
  import {tick, untrack} from 'svelte';
  import {plural, t} from 'svelte-i18n-lingui';
  import {watch} from 'runed';
  import {useDomainQuestions} from './domain-questions.svelte';
  import type {Domain, DomainNode} from './domain-tree';
  import {useCollectDrafts} from './draft.svelte';
  import ExistingWords from './ExistingWords.svelte';
  import type {CollectedWord, WordCollection} from './word-collection.svelte';

  const {node, collection, name, next, onOpen, onLeave}: {
    node: DomainNode,
    collection: WordCollection,
    name: (domain: Domain) => string,
    next: () => DomainNode | undefined,
    onOpen: (domain: Domain) => void,
    onLeave: () => void,
  } = $props();

  const domain = $derived(node.domain);
  const words = $derived(collection.words(domain.id));
  const mine = $derived(words.filter((word) => word.own));
  const questions = useDomainQuestions();
  const cards = $derived.by(() => {
    const list = questions.of(domain.id);
    return list.length ? list : [$t`What words do you know for “${name(domain)}”?`];
  });

  // The question is kept, so that coming back starts where the person stopped.
  const questionKey = untrack(() => `lab-collect-question:${node.domain.id}`);
  let question = $state(Number(localStorage.getItem(questionKey) ?? 0));
  $effect(() => localStorage.setItem(questionKey, String(question)));
  let step = $state<'questions' | 'glosses' | 'end'>('questions');

  const drafts = useCollectDrafts();
  let word = $state(untrack(() => drafts.read(node.domain.id).word));
  $effect(() => drafts.write(domain.id, {word, gloss: ''}));

  let ask = $state<CollectedWord[]>();
  let message = $state('');
  let input = $state<HTMLElement | null>(null);
  let heading = $state<HTMLElement>();

  function add(evenIfExists = false): boolean {
    if (!word.trim()) return true;
    const result = collection.add(domain, word.trim(), '', evenIfExists);
    if (result.kind === 'ask') {
      ask = result.existing;
      return false;
    }
    message = result.kind === 'already' ? $t`"${word.trim()}" is already in this topic.` : $t`Added "${word.trim()}".`;
    clear();
    return true;
  }
  function clear() {
    word = '';
    ask = undefined;
    input?.focus();
  }
  function link(existing: CollectedWord) {
    collection.link(domain, existing);
    message = $t`"${existing.word}" was already in the dictionary. Added to this topic.`;
    clear();
  }
  function onkeydown(event: KeyboardEvent) {
    if (event.key !== 'Enter' || event.isComposing || event.keyCode === 229) return;
    event.preventDefault();
    add(!!ask);
  }

  function turn(by: 1 | -1) {
    if (!add()) return;
    message = '';
    if (question + by >= cards.length) return startGlosses();
    question += by;
    input?.focus();
  }

  // The words are fixed when the round starts, so that a filled in gloss doesn't move the others.
  let toGloss = $state<string[]>([]);
  let glossing = $state(0);
  let gloss = $state('');
  const current = $derived(words.find((item) => item.senseId === toGloss[glossing]));

  function startGlosses() {
    if (!add()) return;
    toGloss = mine.filter((item) => !item.gloss).map((item) => item.senseId);
    glossing = 0;
    gloss = '';
    step = toGloss.length ? 'glosses' : 'end';
  }
  function nextGloss(save: boolean) {
    if (save && gloss.trim() && current) collection.setGloss(domain.id, current, gloss.trim());
    gloss = '';
    if (glossing + 1 < toGloss.length) {
      glossing++;
      input?.focus();
    } else step = 'end';
  }
  function onGlossKeydown(event: KeyboardEvent) {
    if (event.key !== 'Enter' || event.isComposing || event.keyCode === 229) return;
    event.preventDefault();
    if (gloss.trim()) nextGloss(true);
  }

  watch(
    () => step,
    () => void tick().then(() => (step === 'glosses' ? input : heading)?.focus()),
  );
  const nextNode = $derived(step === 'end' ? next() : undefined);
</script>

<section class="mx-auto flex min-h-full w-full max-w-xl flex-col gap-4 pb-4">
  <div class="flex items-baseline justify-between gap-2">
    <h2 class="text-muted-foreground font-medium">{domain.code} {name(domain)}</h2>
    {#if step === 'questions'}
      <span class="text-muted-foreground shrink-0 text-sm tabular-nums">{$t`Question ${question + 1} of ${cards.length}`}</span>
    {:else if step === 'glosses'}
      <span class="text-muted-foreground shrink-0 text-sm tabular-nums">{$t`Gloss ${glossing + 1} of ${toGloss.length}`}</span>
    {/if}
  </div>

  {#if step === 'questions'}
    <div class="bg-muted h-1.5 overflow-hidden rounded-full" aria-hidden="true"><div class="bg-primary h-full" style:width="{((question + 1) / cards.length) * 100}%"></div></div>
    <p bind:this={heading} tabindex="-1" id="card-question" class="text-2xl font-medium text-balance outline-none">{cards[question]}</p>
    <div class="flex gap-2">
      <Input bind:ref={input} bind:value={word} oninput={() => (ask = undefined)} {onkeydown} aria-label={$t`Word`} aria-describedby="card-question"
        placeholder={collection.wordWs.name} enterkeyhint="done" dir="auto" autocapitalize="off" autocorrect="off" autocomplete="off" spellcheck={false}
        class="h-14 text-xl md:text-xl" />
      <Button class="size-14 shrink-0" size="icon" icon="i-mdi-plus" aria-label={$t`Add`} onclick={() => add()} />
    </div>
    {#if ask}
      <ExistingWords {word} domainName={name(domain)} existing={ask} onLink={link} onNew={() => add(true)}
        onCancel={() => { ask = undefined; input?.focus(); }} />
    {/if}
    <span role="status" class="text-muted-foreground min-h-5 text-sm">{message}</span>
    {#if words.length}
      <ul class="flex flex-wrap gap-2" data-testid="domain-words" aria-label={$t`Words in this topic`}>
        {#each words.slice(0, 60) as item (item.senseId)}
          <li class="flex items-center rounded-full border ps-3 {item.own ? 'bg-primary/10 border-primary/30' : 'pe-3 py-1.5'} {item.state === 'failed' ? 'border-destructive' : ''}">
            {item.word}
            {#if item.state === 'failed'}
              <Button variant="link" size="sm" onclick={() => collection.retry(domain.id, item)}>{$t`Not saved. Try again`}</Button>
            {:else if item.own}
              <Button variant="ghost" size="icon" class="rounded-full" icon="i-mdi-close" aria-label={$t`Remove ${item.word}`} onclick={() => collection.remove(domain, item)} />
            {/if}
          </li>
        {/each}
      </ul>
    {/if}
    <div class="bg-background mt-auto [@media(min-height:600px)]:sticky [@media(min-height:600px)]:bottom-0 flex flex-col gap-1 py-2">
      <div class="flex gap-2">
        <Button variant="outline" class="min-h-12" disabled={question === 0} onclick={() => turn(-1)}>{$t`Back`}</Button>
        <Button class="min-h-12 grow" onclick={() => turn(1)}>{question + 1 < cards.length ? $t`Next question` : $t`Finish this topic`}</Button>
      </div>
      {#if question + 1 < cards.length}
        <Button variant="ghost" class="min-h-11" onclick={startGlosses}>{$t`I know no more words`}</Button>
      {/if}
    </div>
  {:else if step === 'glosses' && current}
    <p class="text-muted-foreground">{$t`What does this word mean?`}</p>
    <p class="text-3xl font-semibold" dir="auto">{current.word}</p>
    <Input bind:ref={input} bind:value={gloss} onkeydown={onGlossKeydown} aria-label={$t`Gloss`} placeholder={collection.glossWs.name} enterkeyhint="next" dir="auto"
      autocapitalize="off" autocomplete="off" class="h-14 text-xl md:text-xl" />
    <div class="flex gap-2">
      <Button variant="outline" class="min-h-12" onclick={() => nextGloss(false)}>{$t`Skip`}</Button>
      <Button class="min-h-12 grow" disabled={!gloss.trim()} onclick={() => nextGloss(true)}>{$t`Save`}</Button>
    </div>
  {:else if step === 'end'}
    <div class="flex flex-col items-center gap-4 py-8 text-center">
      <Icon icon="i-mdi-check-circle-outline" class="text-primary size-12" />
      <h3 bind:this={heading} tabindex="-1" class="text-xl font-semibold outline-none">
        {$plural(mine.length, {one: 'You added # word', other: 'You added # words'})}
      </h3>
      {#if nextNode}
        <Button class="h-auto min-h-14 w-full text-base whitespace-normal" onclick={() => onOpen(nextNode.domain)}>{$t`Next topic: ${name(nextNode.domain)}`}</Button>
      {/if}
      <Button variant="outline" class="min-h-12 w-full" onclick={() => { question = 0; step = 'questions'; }}>{$t`Add more to ${name(domain)}`}</Button>
      <Button variant="ghost" class="min-h-12 w-full" onclick={onLeave}>{$t`Stop here`}</Button>
    </div>
  {/if}
</section>
