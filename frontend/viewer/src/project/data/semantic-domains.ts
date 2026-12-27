import type {ISemanticDomain} from '$lib/dotnet-types';
import type {WritingSystemService} from './writing-system-service.svelte';
import {compareDomainCodes} from '$lib/semantic-domains/domain-tree';
import {useProjectContext} from '$project/project-context.svelte';

export function semanticDomainLabel(semanticDomain: Pick<ISemanticDomain, 'code' | 'name'>, writingSystemService: WritingSystemService): string {
  return `${semanticDomain.code} ${writingSystemService.pickBestAlternative(semanticDomain.name, 'analysis')}`.trim();
}

const semanticDomainsSymbol = Symbol.for('fw-lite-semantic-domains');
export function useSemanticDomains() {
  const projectContext = useProjectContext();
  return projectContext.getOrAddAsync(semanticDomainsSymbol, [], async (api) => {
    const semanticDomains = await api.getSemanticDomains();
    return semanticDomains.sort((a, b) => compareDomainCodes(a.code, b.code));
  });
}
