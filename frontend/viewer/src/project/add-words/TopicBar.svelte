<script lang="ts">
  import {Button} from '$lib/components/ui/button';
  import {Input} from '$lib/components/ui/input';
  import * as Dialog from '$lib/components/ui/dialog';
  import {useSemanticDomains, useSemanticDomainSearch, useWritingSystemService} from '$project/data';
  import {semanticDomainLabel} from '$project/data/semantic-domains';
  import type {ISemanticDomain} from '$lib/dotnet-types';
  import {logError} from '$lib/errors/global-errors';
  import {useProjectStorage} from '$lib/storage';
  import {useBackHandler} from '$lib/utils/back-handler.svelte';
  import {untrack} from 'svelte';
  import {t} from 'svelte-i18n-lingui';
  import type {AddedWords} from './added-words.svelte';
  import {restoreTopic, storeTopic} from './stored-topic';
  import {pictureTopics, topicPicture} from './topics';

  /** An optional topic for the words that come next, chosen by picture. */
  const {words}: {words: AddedWords} = $props();
  const domains = useSemanticDomains();
  const search = useSemanticDomainSearch();
  const writingSystems = useWritingSystemService();

  let open = $state(false);
  let parent = $state.raw<ISemanticDomain>();
  let filter = $state('');
  const found = $derived(filter.trim() ? search.search(filter).slice(0, 30).map(({option}) => domains.current.find(({id}) => id === option.id)).filter(domain => !!domain) : undefined);
  const shown = $derived(found ?? pictureTopics(domains.current, parent));
  const next = $derived.by(() => {
    if (!words.topic) return undefined;
    const all = pictureTopics(domains.current).flatMap(top => pictureTopics(domains.current, top));
    const topicCode = words.topic.code;
    const index = all.findLastIndex(({code}) => topicCode === code || topicCode.startsWith(`${code}.`));
    return all[(index + 1) % all.length];
  });
  const name = (domain: ISemanticDomain) => writingSystems.pickBestAlternative(domain.name, 'analysis') || domain.code;

  // After a phone call or a flat battery the words would get no topic, and nobody would notice
  const stored = useProjectStorage().addWordsTopic;
  let restoredFor: AddedWords | undefined;
  $effect(() => {
    if (stored.loading || !domains.current.length || restoredFor === words) return;
    restoredFor = words;
    untrack(() => {
      const topicId = restoreTopic(stored.current, words.user);
      words.topic ??= domains.current.find(({id}) => id === topicId);
    });
  });

  function choose(domain?: ISemanticDomain) {
    words.topic = domain;
    void stored.set(domain ? storeTopic(domain.id, words.user) : '').catch(logError);
    words.current = undefined; // the next word is about something else
    open = false;
  }

  function press(domain: ISemanticDomain) {
    if (!found && !parent && pictureTopics(domains.current, domain).length) parent = domain;
    else choose(domain);
  }

  useBackHandler({addToStack: () => open, onBack: () => { if (parent && !filter) parent = undefined; else open = false; }, key: 'topic-pictures'});
</script>

{#if domains.current.length}
  <Button variant="outline" class="h-14 min-w-14 max-w-full gap-2 px-3" title={words.topic ? $t`Change the topic` : $t`Select a topic`}
    onclick={() => { parent = undefined; filter = ''; open = true; }}>
    {#if words.topic}
      <span class="text-3xl" aria-hidden="true">{topicPicture(words.topic.code)}</span>
      <span class="truncate text-sm">{name(words.topic)}</span>
    {:else}
      <span class="text-2xl grayscale" aria-hidden="true">🐄🌳🏠</span>
    {/if}
  </Button>
  {#if words.topic}
    <Button variant="ghost" size="icon" class="max-h-none max-w-none size-12 shrink-0" icon="i-mdi-close" title={$t`No topic`} onclick={() => choose()} />
    {#if next}
      <Button variant="ghost" size="icon" class="ms-auto max-h-none max-w-none size-14 shrink-0" icon="i-mdi-arrow-right-bold" iconProps={{class: 'size-8 rtl:rotate-180'}} title={$t`Next topic: ${name(next)}`} onclick={() => choose(next)} />
    {/if}
  {/if}
{/if}

<Dialog.Root bind:open>
  <Dialog.DialogContent class="grid-rows-[auto_auto_1fr] sm:max-w-xl" onOpenAutoFocus={(event) => event.preventDefault()}>
    <Dialog.DialogHeader>
      <Dialog.DialogTitle class="flex min-h-12 items-center gap-2">
        {#if parent && !found}
          <Button variant="ghost" size="icon" class="max-h-none max-w-none size-12" icon="i-mdi-arrow-left" iconProps={{class: 'size-7 rtl:rotate-180'}} title={$t`All topics`} onclick={() => (parent = undefined)} />
          <span class="text-3xl" aria-hidden="true">{topicPicture(parent.code)}</span>{name(parent)}
        {:else}{$t`Select a topic`}{/if}
      </Dialog.DialogTitle>
    </Dialog.DialogHeader>
    <Input type="search" bind:value={filter} placeholder={$t`Find a topic`} aria-label={$t`Find a topic`} />
    <ul class="grid min-h-0 grid-cols-3 content-start gap-2 overflow-y-auto" data-testid="topics">
      {#each shown as domain (domain.id)}
        <li>
          <button type="button" class="bg-card hover:bg-accent flex h-full w-full flex-col items-center gap-1 rounded-lg border p-2" data-topic={domain.code} onclick={() => press(domain)} title={semanticDomainLabel(domain, writingSystems)}>
            <span class="text-5xl" aria-hidden="true">{topicPicture(domain.code)}</span>
            <span class="text-muted-foreground text-center text-xs wrap-anywhere">{name(domain)}</span>
          </button>
        </li>
      {/each}
    </ul>
  </Dialog.DialogContent>
</Dialog.Root>
