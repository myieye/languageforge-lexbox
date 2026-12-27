import type {IChangeEntity} from '$lib/dotnet-types';

/** The word that goes, if this change merges two words. A merge has one change on each, and either one tells. */
export function mergedEntryIdOf(change: IChangeEntity): string | undefined {
  const values = Object.fromEntries(Object.entries(change.change).map(([key, value]) => [key.toLowerCase(), value as unknown]));
  if (values.$type === 'Merge:Entry') return change.entityId;
  if (values.$type === 'TakeMerged:Entry' && typeof values.fromid === 'string') return values.fromid;
  return undefined;
}
