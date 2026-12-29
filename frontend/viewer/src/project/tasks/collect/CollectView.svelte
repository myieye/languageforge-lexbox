<script lang="ts">
  import {IsMobile} from '$lib/hooks/is-mobile.svelte';
  import {useMiniLcmApi} from '$lib/services/service-provider';
  import type {QueryParamState} from '$lib/utils/url.svelte';
  import {Button} from '$lib/components/ui/button';
  import {onErrorEvent} from '$lib/errors/global-errors';
  import {useSemanticDomains, useWritingSystemService} from '$project/data';
  import {useProjectContext} from '$project/project-context.svelte';
  import {t} from 'svelte-i18n-lingui';
  import {watch} from 'runed';
  import DomainOverview from './DomainOverview.svelte';
  import DomainPage from './DomainPage.svelte';
  import {DomainTree, type Domain} from './domain-tree';
  import {WordCollection} from './word-collection.svelte';

  const {domainParam}: {domainParam: QueryParamState} = $props();

  const semanticDomains = useSemanticDomains();
  const writingSystems = useWritingSystemService();
  const collection = new WordCollection(useMiniLcmApi(), writingSystems);
  collection.load().catch(onErrorEvent);

  const tree = $derived(new DomainTree(semanticDomains.current));
  const node = $derived(tree.get(domainParam.current));

  // The last domain is remembered on this device.
  const lastKey = `lab-collect-last:${useProjectContext().projectCode}`;
  let lastId = $state(localStorage.getItem(lastKey) ?? '');
  watch(() => node?.domain.id, id => {
    if (!id) return;
    lastId = id;
    localStorage.setItem(lastKey, id);
  });
  const last = $derived(tree.get(lastId));

  const name = (domain: Domain) => writingSystems.pickBestAlternative(domain.name, 'analysis') || domain.code;
  // Back leads to the overview, not through every domain.
  const open = (domain: Domain) => domainParam.set(domain.id, {replace: !!node});
</script>

{#if semanticDomains.current.length}
  <div class="grid gap-8 md:grid-cols-[minmax(18rem,24rem)_minmax(0,1fr)]">
    {#if !node || !IsMobile.value}
      <div class="flex flex-col gap-3">
        {#if last && !node}
          <Button class="h-auto min-h-12 justify-start text-start whitespace-normal" icon="i-mdi-play" onclick={() => open(last.domain)}>
            {$t`Continue: ${last.domain.code} ${name(last.domain)}`}
          </Button>
        {/if}
        <DomainOverview {tree} {collection} {name} selectedId={node?.domain.id ?? lastId} onSelect={open} />
      </div>
    {/if}
    {#if node}
      {#key node.domain.id}
        <DomainPage {node} {tree} {collection} {name} onOpen={open} onOverview={() => domainParam.current = ''} />
      {/key}
    {:else if !IsMobile.value}
      <p class="text-muted-foreground self-start rounded-lg border border-dashed p-4">{$t`Pick a topic and type the words you know for it.`}</p>
    {/if}
  </div>
{:else if !semanticDomains.loading}
  <p class="text-muted-foreground">{$t`This project has no semantic domains.`}</p>
{/if}
