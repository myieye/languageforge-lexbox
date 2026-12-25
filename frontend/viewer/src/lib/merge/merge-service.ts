import type {IEntry, IMiniLcmJsInvokable} from '$lib/dotnet-types';
import type {MergePlan} from './merge-plan';

/**
 * Prototype only: the backend can't merge yet, so only the in-browser demo saves. The real thing is one MergeEntries
 * call, because everything has to go in one commit.
 */
export interface MergingApi {
  labMerge(plan: MergePlan, before: {target: IEntry; source: IEntry}): Promise<{undo: () => Promise<void>}>;
}

export function canMerge(api: IMiniLcmJsInvokable): api is IMiniLcmJsInvokable & MergingApi {
  return 'labMerge' in api;
}
