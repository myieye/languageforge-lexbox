<script lang="ts">
  import ChoiceRow from '$lib/components/ChoiceRow.svelte';
  import {Button} from '$lib/components/ui/button';
  import {Input} from '$lib/components/ui/input';
  import {Skeleton} from '$lib/components/ui/skeleton';
  import {Switch} from '$lib/components/ui/switch';
  import {useSemanticDomainSearch} from '$project/data';
  import {plural, t} from 'svelte-i18n-lingui';
  import {coverage, type Domain, type DomainNode, type DomainTree} from './domain-tree';
  import type {WordCollection} from './word-collection.svelte';

  const {tree, collection, selectedId, name, onSelect}: {
    tree: DomainTree,
    collection: WordCollection,
    selectedId?: string,
    name: (domain: Domain) => string,
    onSelect: (domain: Domain) => void,
  } = $props();

  const domainSearch = useSemanticDomainSearch();
  const MAX_FOUND = 30;

  let filter = $state('');
  let onlyEmpty = $state(false);
  // Opens where the selected domain is; after that the person decides.
  let openId = $derived.by(() => {
    const node = selectedId ? tree.get(selectedId) : undefined;
    return node?.children.length ? node.domain.id : node?.parent?.domain.id;
  });

  const openNode = $derived(openId ? tree.get(openId) : undefined);
  const level = $derived((openNode?.children ?? tree.roots).filter(shown));
  const total = $derived(coverage(openNode ? [openNode] : tree.roots, collection.hasWords));
  const found = $derived(
    filter.trim()
      ? domainSearch
          .search(filter)
          .flatMap(({option, reason}) => {
            const node = tree.get(option.id);
            return node && shown(node) ? [{node, reason}] : [];
          })
          .slice(0, MAX_FOUND)
      : undefined,
  );

  function shown(node: DomainNode): boolean {
    if (!onlyEmpty) return true;
    const {covered, total} = coverage([node], collection.hasWords);
    return covered < total;
  }

  function pick(node: DomainNode) {
    if (!filter.trim() && node.children.length) openId = node.domain.id;
    else onSelect(node.domain);
  }
</script>

{#snippet count(node: DomainNode, self = false)}
  {@const own = collection.words(node.domain.id).length}
  {#if collection.loading}
    <Skeleton class="my-0.5 h-4 w-24" />
  {:else if node.children.length && !self}
    {@const {covered, total} = coverage([node], collection.hasWords)}
    <span class="flex items-center gap-2">
      <span class="bg-muted h-1.5 w-16 shrink-0 overflow-hidden rounded-full" aria-hidden="true">
        <span class="bg-primary block h-full" style:width="{covered ? Math.max(4, covered / total * 100) : 0}%"></span>
      </span>
      {$t`${covered} of ${total} topics have words`}
    </span>
  {:else if own}
    {$plural(own, {one: '# word', other: '# words'})}
  {:else}
    {$t`No words yet`}
  {/if}
{/snippet}

{#snippet row(node: DomainNode, self = false, reason?: string)}
  <li>
    <ChoiceRow starts={self || !node.children.length || !!filter.trim()} selected={selectedId === node.domain.id && (self || !node.children.length)}
      data-domain-code={node.domain.code}
      onclick={() => self ? onSelect(node.domain) : pick(node)}>
      <span class="font-medium">
        {#if self}{$t`Words for ${name(node.domain)} itself`}{:else}<span class="text-muted-foreground font-normal tabular-nums">{node.domain.code}</span> {name(node.domain)}{/if}
      </span>
      {#if reason}<span class="text-sm">{reason}</span>{/if}
      <span class="text-muted-foreground text-sm tabular-nums">{@render count(node, self || !!filter.trim())}</span>
    </ChoiceRow>
  </li>
{/snippet}

<div class="flex flex-col gap-3">
  <Input type="search" bind:value={filter} placeholder={$t`Find a topic, like "choir"`} aria-label={$t`Find a topic`} class="md:text-base" />
  <label class="flex min-h-6 items-center gap-2 text-sm"><Switch bind:checked={onlyEmpty} />{$t`Only where words are missing`}</label>
  {#if found}
    <ul class="flex flex-col divide-y overflow-hidden rounded-lg border" data-testid="domains-found">
      {#each found as {node, reason} (node.domain.id)}{@render row(node, false, reason)}{:else}
        <li class="text-muted-foreground p-4">{$t`No topics found. Try a more general word.`}</li>
      {/each}
    </ul>
  {:else}
    {#if openNode}
      <div class="flex items-start gap-1">
        <Button variant="ghost" size="icon" icon="i-mdi-arrow-up" class="shrink-0" aria-label={$t`One level up`}
          onclick={() => openId = openNode.parent?.domain.id} />
        <div class="min-w-0 pt-1.5">
          <h2 class="text-base font-semibold">{openNode.domain.code} {name(openNode.domain)}</h2>
          <p class="text-muted-foreground text-sm tabular-nums">{@render count(openNode)}</p>
        </div>
      </div>
    {:else if !collection.loading}
      <p class="text-muted-foreground text-sm tabular-nums">{$t`${total.covered} of ${total.total} topics have words`}</p>
    {/if}
    <ul class="flex flex-col divide-y overflow-hidden rounded-lg border" data-testid="domain-level">
      {#if openNode}{@render row(openNode, true)}{/if}
      {#each level as node (node.domain.id)}{@render row(node)}{/each}
    </ul>
  {/if}
</div>
