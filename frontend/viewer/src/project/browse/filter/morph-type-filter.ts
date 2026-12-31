import {MorphTypeKind, ViewBase, type IMorphType} from '$lib/dotnet-types';
import {MORPH_TYPE_GROUPS, morphTypeGroup, WORDS_AND_PHRASES} from '$project/data/morph-type-groups';
import type {MorphTypesService} from '$project/data/morph-types.svelte';

/** 'all' and [] both mean no filter. May hold kinds that aren't listed (e.g. the Lite default). */
export type MorphTypeFilter = MorphTypeKind[] | 'all';
export type CheckState = 'all' | 'some' | 'none';

export function viewDefaultMorphTypeFilter(base: ViewBase): MorphTypeFilter {
  return base === ViewBase.FwLite ? [...WORDS_AND_PHRASES] : 'all';
}

export function isNoFilter(filter: MorphTypeFilter): boolean {
  return filter === 'all' || filter.length === 0;
}

function filterKey(filter: MorphTypeFilter): string {
  return filter === 'all' ? '' : [...filter].sort().join();
}

export function sameFilter(a: MorphTypeFilter, b: MorphTypeFilter): boolean {
  return filterKey(a) === filterKey(b);
}

/**
 * The morph types that an entry uses. An unused one is there only while the filter picks it, so that it can be cleared.
 * In a group that is selected as a whole (e.g. the Lite default) nobody picked it, so it stays out while others there are used.
 */
export function offeredMorphTypes(filter: MorphTypeFilter, {current, error, entryCount}: Pick<MorphTypesService, 'current' | 'error' | 'entryCount'>): IMorphType[] {
  const picked = filter === 'all' ? [] : filter;
  const types = current.filter(type => !type.deletedAt && type.kind !== MorphTypeKind.Unknown);
  const used = types.map(({kind}) => kind).filter(entryCount);
  // Without counts, or without entries
  if (error || !used.length) return types;
  const wholeGroups = MORPH_TYPE_GROUPS.filter(({kinds}) => kinds.every(k => picked.includes(k)) && kinds.some(k => used.includes(k)));
  return types.filter(({kind}) => used.includes(kind)
    || (picked.includes(kind) && !wholeGroups.some(({kinds}) => kinds.includes(kind))));
}

export function selectedKinds(filter: MorphTypeFilter, listed: readonly MorphTypeKind[]): MorphTypeKind[] {
  return filter === 'all' ? [...listed] : filter;
}

export function checkState(selected: readonly MorphTypeKind[], kinds: readonly MorphTypeKind[]): CheckState {
  const count = kinds.filter(k => selected.includes(k)).length;
  return count === 0 ? 'none' : count === kinds.length ? 'all' : 'some';
}

function normalize(kinds: MorphTypeKind[], listed: readonly MorphTypeKind[]): MorphTypeFilter {
  return listed.length > 0 && listed.every(k => kinds.includes(k)) ? 'all' : kinds;
}

export function toggleAll(filter: MorphTypeFilter, listed: readonly MorphTypeKind[]): MorphTypeFilter {
  return checkState(selectedKinds(filter, listed), listed) === 'all' ? [] : 'all';
}

/** groupKinds: the group's full definition, so toggling also covers kinds that aren't listed. */
export function toggleGroup(filter: MorphTypeFilter, groupKinds: readonly MorphTypeKind[], listed: readonly MorphTypeKind[]): MorphTypeFilter {
  const selected = selectedKinds(filter, listed);
  const without = selected.filter(k => !groupKinds.includes(k));
  const listedInGroup = listed.filter(k => groupKinds.includes(k));
  return checkState(selected, listedInGroup) === 'all' ? without : normalize([...without, ...groupKinds], listed);
}

export function toggleKind(filter: MorphTypeFilter, kind: MorphTypeKind, listed: readonly MorphTypeKind[]): MorphTypeFilter {
  const selected = selectedKinds(filter, listed);
  if (!selected.includes(kind)) return normalize([...selected, kind], listed);
  // The rest of its group that isn't listed was only selected with the whole group
  const group = morphTypeGroup(kind).kinds;
  return selected.filter(k => k !== kind && (listed.includes(k) || !group.includes(k)));
}

export function toGridify(filter: MorphTypeFilter): string | undefined {
  if (filter === 'all' || filter.length === 0) return undefined;
  return '(' + filter.map(mt => `MorphType=${mt}`).join('|') + ')';
}
