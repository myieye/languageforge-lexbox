import type {IChangeEntity} from '$lib/dotnet-types';

/**
 * The two words of a change that merges them. A merge has one change on each, and either one tells.
 * With `eitherOne` false, only the one on the merged word counts.
 */
export function mergedEntryOf(change: IChangeEntity, eitherOne: boolean): {mergedId: string; intoId: string} | undefined {
  const values = Object.fromEntries(Object.entries(change.change).map(([key, value]) => [key.toLowerCase(), value as unknown]));
  const other = values[values.$type === 'Merge:Entry' ? 'intoid' : 'fromid'];
  if (typeof other !== 'string') return undefined;
  if (values.$type === 'Merge:Entry') return {mergedId: change.entityId, intoId: other};
  if (eitherOne && values.$type === 'TakeMerged:Entry') return {mergedId: other, intoId: change.entityId};
  return undefined;
}
