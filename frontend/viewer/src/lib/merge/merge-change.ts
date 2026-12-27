import type {IChangeEntity} from '$lib/dotnet-types';

/** Whether these changes merge this entry or sense into another one. In the snapshots it is just deleted. */
export function isMergedBy(changes: IChangeEntity[], entityId: string): boolean {
  return changes.some(change => change.entityId === entityId && ['Merge:Entry', 'Merge:Sense'].includes((change.change as {$type?: string}).$type ?? ''));
}

/** The word that goes, if this change merges two words. A merge has one change on each, and either one tells. */
export function mergedEntryIdOf(change: IChangeEntity): string | undefined {
  const values = Object.fromEntries(Object.entries(change.change).map(([key, value]) => [key.toLowerCase(), value as unknown]));
  if (values.$type === 'Merge:Entry') return change.entityId;
  if (values.$type === 'TakeMerged:Entry' && typeof values.fromid === 'string') return values.fromid;
  return undefined;
}
