import type {IChangeEntity} from '$lib/dotnet-types';

function changeType(change: IChangeEntity | undefined): string | undefined {
  return (change?.change as {$type?: string} | undefined)?.$type;
}

/** Whether this change merges its entry or sense into another one. In the snapshots it is just deleted. */
export function isMerge(change: IChangeEntity | undefined): boolean {
  return changeType(change)?.startsWith('Merge:') ?? false;
}

/** The word that goes, if this change merges two words. */
export function mergedEntryIdOf(change: IChangeEntity): string | undefined {
  return changeType(change) === 'Merge:Entry' ? change.entityId : undefined;
}
