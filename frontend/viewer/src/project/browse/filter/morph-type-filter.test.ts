import {describe, expect, it} from 'vitest';
import {MorphTypeKind, ViewBase, type IMorphType} from '$lib/dotnet-types';
import {AFFIXES, CLITICS, WORDS_AND_PHRASES} from '$project/data/morph-type-groups';
import {checkState, offeredMorphTypes, sameFilter, toggleAll, toggleGroup, toggleKind, toGridify, viewDefaultMorphTypeFilter, type MorphTypeFilter} from './morph-type-filter';

const {Prefix: prefix, Stem: stem, Suffix: suffix, Root: root} = MorphTypeKind;
// Like the demo project: lists only a few kinds
const listed = [prefix, stem, suffix];

describe('morph type groups', () => {
  it('cover every MorphTypeKind except Unknown exactly once', () => {
    const grouped = [...WORDS_AND_PHRASES, ...AFFIXES, ...CLITICS].sort();
    const kinds = Object.values(MorphTypeKind).filter(k => k !== MorphTypeKind.Unknown).sort();
    expect(grouped).toEqual(kinds);
  });
});

describe('offered morph types', () => {
  function offered(filter: MorphTypeFilter, entryCounts: Partial<Record<MorphTypeKind, number>>, extra?: {error?: Error, deleted?: MorphTypeKind}) {
    const current = Object.values(MorphTypeKind).map(kind => ({kind, deletedAt: kind === extra?.deleted ? '2026-01-01' : undefined}) as IMorphType);
    return offeredMorphTypes(filter, {current, error: extra?.error, entryCount: kind => entryCounts[kind] ?? 0}).map(({kind}) => kind).sort();
  }
  const everything = [...WORDS_AND_PHRASES, ...AFFIXES, ...CLITICS].sort();

  it('are those that an entry uses', () => {
    expect(offered('all', {[stem]: 3, [suffix]: 1})).toEqual([stem, suffix]);
    expect(offered([], {[stem]: 3, [suffix]: 1})).toEqual([stem, suffix]);
    expect(offered('all', {[stem]: 3, [suffix]: 1}, {deleted: suffix})).toEqual([stem]);
  });

  it('include one that was picked and is no longer used, so that it can be cleared', () => {
    expect(offered([suffix], {[stem]: 3})).toEqual([stem, suffix]);
    expect(offered([suffix], {[stem]: 3, [prefix]: 1})).toEqual([prefix, stem, suffix]);
  });

  it('leave out the unused ones of a whole group, unless none of it is used', () => {
    expect(offered([...WORDS_AND_PHRASES], {[stem]: 3, [suffix]: 1})).toEqual([stem, suffix]);
    expect(offered([...WORDS_AND_PHRASES, prefix], {[stem]: 3})).toEqual([prefix, stem]);
    expect(offered([...AFFIXES], {[stem]: 3})).toEqual([...AFFIXES, stem].sort());
  });

  it('are all of them when the counts could not be fetched, and in a project without words', () => {
    expect(offered('all', {[stem]: 3}, {error: new Error('offline')})).toEqual(everything);
    expect(offered('all', {})).toEqual(everything);
  });
});

describe('morph type filter', () => {
  it('defaults to words and phrases in Lite and no filter in Classic', () => {
    expect(viewDefaultMorphTypeFilter(ViewBase.FwLite)).toEqual(WORDS_AND_PHRASES);
    expect(viewDefaultMorphTypeFilter(ViewBase.FieldWorks)).toBe('all');
  });

  it('treats all and empty as the same no-op filter, ignoring order', () => {
    expect(sameFilter([], 'all')).toBe(true);
    expect(sameFilter([stem, root], [root, stem])).toBe(true);
    expect(toGridify([])).toBeUndefined();
    expect(toGridify('all')).toBeUndefined();
    expect(toGridify([stem, root])).toBe('(MorphType=Stem|MorphType=Root)');
  });

  it('toggling a fully selected group off removes its unlisted kinds too', () => {
    expect(toggleGroup([...WORDS_AND_PHRASES, prefix], WORDS_AND_PHRASES, listed)).toEqual([prefix]);
  });

  it('toggling a group on adds its full definition', () => {
    expect(sameFilter(toggleGroup([], WORDS_AND_PHRASES, listed), [...WORDS_AND_PHRASES])).toBe(true);
  });

  it('selecting every listed kind becomes all', () => {
    expect(toggleGroup([...WORDS_AND_PHRASES], AFFIXES, listed)).toBe('all');
    expect(toggleKind([prefix, stem], suffix, listed)).toBe('all');
  });

  it('toggling a kind off from all keeps the other listed kinds', () => {
    expect(toggleKind('all', stem, listed)).toEqual([prefix, suffix]);
  });

  it('toggling a kind off a whole group leaves nothing behind that is not listed', () => {
    expect(toggleKind([...WORDS_AND_PHRASES, ...AFFIXES], stem, [stem, root, suffix])).toEqual([root, ...AFFIXES]);
    expect(toggleKind([...WORDS_AND_PHRASES], stem, listed)).toEqual([]);
  });

  it('toggling a kind on adds just that kind', () => {
    expect(toggleKind([], stem, listed)).toEqual([stem]);
  });

  it('toggling a partly selected group selects the whole group', () => {
    expect(checkState([prefix], AFFIXES.filter(k => listed.includes(k)))).toBe('some');
    expect(toggleGroup([prefix], AFFIXES, [prefix, suffix, root])).toEqual(AFFIXES);
  });

  it('toggling a group off from all keeps the other listed kinds', () => {
    expect(toggleGroup('all', AFFIXES, listed)).toEqual([stem]);
  });

  it('toggles all on and off', () => {
    expect(toggleAll([stem], listed)).toBe('all');
    expect(toggleAll('all', listed)).toEqual([]);
  });
});
