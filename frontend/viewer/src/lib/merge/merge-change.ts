import type {IChangeEntity} from '$lib/dotnet-types';

function changeType(change: IChangeEntity | undefined): string | undefined {
  return (change?.change as {$type?: string} | undefined)?.$type;
}

/** Whether this change merges its entry or sense into another one. In the snapshots it is just deleted. */
export function isMerge(change: IChangeEntity | undefined): boolean {
  return changeType(change)?.startsWith('Merge:') ?? false;
}

/** Whether this change links two words as a variant or a component. */
export function isNewLink(change: IChangeEntity | undefined): boolean {
  return ['AddVariantChange', 'AddEntryComponentChange'].includes(changeType(change) ?? '');
}

/** The word that goes, if this change merges two words. */
export function mergedEntryIdOf(change: IChangeEntity): string | undefined {
  return changeType(change) === 'Merge:Entry' ? change.entityId : undefined;
}
