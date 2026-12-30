import type {IReversalIndex} from '$lib/dotnet-types/generated-types/MiniLcm/Models/IReversalIndex';
import {useProjectContext} from '$project/project-context.svelte';

const symbol = Symbol.for('fw-lite-reversal-indexes');

/** The reversal indexes that have entries. The sidebar, which is always there, refetches them after a sync. */
export function useReversalIndexes() {
  return useProjectContext().getOrAddAsync<IReversalIndex[]>(symbol, [], api => api.getReversalIndexes());
}
