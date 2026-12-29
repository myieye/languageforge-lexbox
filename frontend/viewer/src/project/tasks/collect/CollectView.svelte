<script lang="ts">
  import {useMiniLcmApi} from '$lib/services/service-provider';
  import type {QueryParamState} from '$lib/utils/url.svelte';
  import {Button} from '$lib/components/ui/button';
  import {Skeleton} from '$lib/components/ui/skeleton';
  import {onErrorEvent} from '$lib/errors/global-errors';
  import {useSemanticDomains, useWritingSystemService} from '$project/data';
  import {useProjectContext} from '$project/project-context.svelte';
  import {t} from 'svelte-i18n-lingui';
  import {watch} from 'runed';
  import DomainCards from './DomainCards.svelte';
  import DomainOverview from './DomainOverview.svelte';
  import {DomainTree, type Domain} from './domain-tree';
  import {WordCollection} from './word-collection.svelte';

  const {domainParam}: {domainParam: QueryParamState} = $props();

  const semanticDomains = useSemanticDomains();
  const writingSystems = useWritingSystemService();
  const collection = new WordCollection(useMiniLcmApi(), writingSystems);
  collection.load().catch(onErrorEvent);

  const tree = $derived(new DomainTree(semanticDomains.current));
  const node = $derived(tree.get(domainParam.current));

  // The last topic and question are remembered on this device.
  const lastKey = `lab-collect-last:${useProjectContext().projectCode}`;
  let lastId = $state(localStorage.getItem(lastKey) ?? '');
  watch(
    () => node?.domain.id,
    (id) => {
      if (!id) return;
      lastId = id;
      localStorage.setItem(lastKey, id);
    },
  );
  const last = $derived(tree.get(lastId));
  const nextEmpty = (id?: string) => tree.next(id, ({domain}) => !collection.hasWords(domain.id));
  const suggested = $derived(collection.loading ? undefined : nextEmpty(lastId));

  let choosing = $state(false);
  const name = (domain: Domain) => writingSystems.pickBestAlternative(domain.name, 'analysis') || domain.code;
  const open = (domain: Domain) => domainParam.set(domain.id, {replace: !!node});
</script>

{#if node}
  {#key node.domain.id}
    <DomainCards {node} {collection} {name} next={() => nextEmpty(node.domain.id)} onOpen={open} onLeave={() => (domainParam.current = '')} />
  {/key}
{:else if semanticDomains.current.length}
  <div class="mx-auto flex max-w-xl flex-col gap-4">
    <p class="text-lg">{$t`You get questions about one topic at a time. Type every word that comes to mind.`}</p>
    {#if last}
      <Button class="h-auto min-h-14 justify-start text-start text-base whitespace-normal" icon="i-mdi-play" onclick={() => open(last.domain)}>
        {$t`Continue with ${name(last.domain)}`}
      </Button>
    {/if}
    {#if suggested}
      <Button variant={last ? 'outline' : 'default'} class="h-auto min-h-14 justify-start text-start text-base whitespace-normal" icon="i-mdi-play" onclick={() => open(suggested.domain)}>
        {$t`Start with ${name(suggested.domain)}, which has no words yet`}
      </Button>
    {:else if collection.loading}
      <Skeleton class="h-14 w-full" />
    {/if}
    <Button variant="ghost" class="min-h-12 justify-start" icon={choosing ? 'i-mdi-chevron-up' : 'i-mdi-chevron-down'} aria-expanded={choosing} onclick={() => (choosing = !choosing)}>
      {$t`Choose a topic`}
    </Button>
    {#if choosing}<DomainOverview {tree} {collection} {name} selectedId={lastId} onSelect={open} />{/if}
  </div>
{:else if !semanticDomains.loading}
  <p class="text-muted-foreground">{$t`This project has no semantic domains.`}</p>
{/if}
