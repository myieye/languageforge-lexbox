import type {ISemanticDomain} from '$lib/dotnet-types';
import type {OptionTree} from '$lib/components/ui/select/option-tree';
import {findDomainParents} from '$lib/semantic-domains/domain-tree';
import {SemanticDomainSearch} from '$lib/semantic-domains/semantic-domain-search';
import type {ReadonlyDeep} from 'type-fest';
import {semanticDomainLabel, useSemanticDomains} from './semantic-domains';
import {useWritingSystemService} from './writing-system-service.svelte';

type Domain = ReadonlyDeep<ISemanticDomain>;

async function importExampleWords(): Promise<Record<string, string>> {
  return (await import('$lib/semantic-domains/example-words.en.json')).default;
}

/**
 * Finds semantic domains by code, name and, in projects that use English for analysis,
 * by the example words of the standard domains.
 */
export function useSemanticDomainSearch(importWords = importExampleWords) {
  const semanticDomains = useSemanticDomains();
  const writingSystemService = useWritingSystemService();
  const usesEnglish = $derived(writingSystemService.analysisNoAudio.some(({wsId}) => /^en(-|$)/i.test(wsId)));

  let exampleWords = $state.raw<Record<string, string>>({});
  let loading: Promise<void> | undefined;

  async function loadExampleWords() {
    try {
      exampleWords = await importWords();
    } catch (error) {
      loading = undefined; // so the next search tries again
      throw error;
    }
  }

  function name(domain: Domain) {
    return writingSystemService.pickBestAlternative(domain.name, 'analysis');
  }

  const index = $derived(
    new SemanticDomainSearch<Domain>(
      semanticDomains.current.map((domain) => ({
        domain,
        code: domain.code,
        name: name(domain),
        exampleWords: exampleWords[domain.id]?.split('; ') ?? [],
      })),
    ),
  );

  const parents = $derived(findDomainParents<Domain>(semanticDomains.current));
  const tree: OptionTree<Domain> = {
    parent: (domain) => parents.get(domain.id),
    pathName: (domain) => name(domain) || domain.code,
  };

  function search(filter: string) {
    // Half a megabyte, so only once somebody searches; the results refresh when it's there.
    if (usesEnglish) loading ??= loadExampleWords();
    return index.search(filter);
  }

  return {
    label: (domain: Domain) => semanticDomainLabel(domain, writingSystemService),
    search,
    tree,
  };
}
