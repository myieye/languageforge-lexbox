import {describe, expect, it} from 'vitest';
import type {IEntry, IVariant} from '$lib/dotnet-types';
import {defaultEntry} from '$lib/utils';
import {unspecifiedVariantTypeId} from '$project/data/variant-types';
import {deleteWarning, isVariant, mainEntries, mainHeadwords, toggleTypes, variantKey} from './variant-links';

function link(over: Partial<IVariant>): IVariant {
  return {id: 'l', variantEntryId: 'v', mainEntryId: 'm', types: [], hideMinorEntry: false, comment: {}, ...over};
}
function entry(over: Partial<IEntry>): IEntry {
  return {...defaultEntry(), ...over};
}

describe('variant links', () => {
  it('tells a link to a sense from a link to its entry', () => {
    expect(variantKey(link({}))).not.toBe(variantKey(link({mainSenseId: 's'})));
    expect(variantKey(link({id: 'a'}))).toBe(variantKey(link({id: 'b'})));
  });

  it('marks the variant, not the main entry', () => {
    expect(isVariant(entry({variantOf: [link({})]}))).toBe(true);
    expect(isVariant(entry({variants: [link({})]}))).toBe(false);
  });

  it('names a main entry once, also when two of its senses are linked', () => {
    const variantOf = [link({mainHeadword: 'colour'}), link({mainHeadword: 'colour', mainSenseId: 's'}), link({mainEntryId: 'n', mainHeadword: 'hue'})];
    expect(mainHeadwords(entry({variantOf}))).toBe('colour, hue');
  });

  it('gives each main entry the types of all links to it, once and without "Unspecified"', () => {
    const variantOf = [
      link({mainHeadword: 'colour', types: [{id: unspecifiedVariantTypeId}]}),
      link({mainHeadword: 'colour', mainSenseId: 's', types: [{id: 'a'}, {id: 'b'}]}),
      link({mainHeadword: 'colour', mainSenseId: 't', types: [{id: 'b'}]}),
      link({mainEntryId: 'n', mainHeadword: 'hue'}),
    ];
    expect(mainEntries(entry({variantOf}), types => types.map(({id}) => id))).toEqual([
      {id: 'm', headword: 'colour', types: 'a, b'},
      {id: 'n', headword: 'hue', types: ''},
    ]);
  });

  it('still says there is a main entry when it has no headword in the default writing system', () => {
    expect(mainHeadwords(entry({variantOf: [link({mainHeadword: ''})]}))).toBe('–');
  });
});

describe('toggling types', () => {
  it('replaces "Unspecified" with the first real type', () => {
    expect(toggleTypes([{id: unspecifiedVariantTypeId}], [{id: 'a', on: true}, {id: 'b', on: true}]))
      .toEqual([{id: 'a'}, {id: 'b'}]);
  });
  it('brings "Unspecified" back when the real type is unticked again, unless it was unticked itself', () => {
    const types = [{id: unspecifiedVariantTypeId}];
    expect(toggleTypes(types, [{id: 'a', on: true}, {id: 'a', on: false}])).toEqual(types);
    expect(toggleTypes(types, [{id: unspecifiedVariantTypeId, on: false}])).toEqual([]);
  });
  it('takes a tick back, and leaves the other types alone', () => {
    const types = [{id: 'x'}, {id: 'y'}];
    expect(toggleTypes(types, [{id: 'a', on: true}, {id: 'a', on: false}])).toEqual(types);
    expect(toggleTypes(types, [{id: 'a', on: true}])).toEqual([...types, {id: 'a'}]);
    expect(toggleTypes(types, [{id: 'x', on: false}, {id: 'x', on: true}])).toEqual(types);
  });
});

describe('delete warning', () => {
  const variants = [link({variantHeadword: 'color'}), link({variantEntryId: 'w', variantHeadword: 'kolor', mainSenseId: 's'})];

  it('is absent without links', () => {
    expect(deleteWarning(entry({}))).toBeUndefined();
  });
  it('names the variants that lose their link, and what the entry is a variant of', () => {
    expect(deleteWarning(entry({variants}))).toContain('color, kolor');
    expect(deleteWarning(entry({variantOf: [link({mainHeadword: 'colour'})]}))).toBe('It is a variant of colour.');
  });
  it('for a sense, names only the variants of that sense', () => {
    const withBoth = entry({variants, variantOf: [link({mainHeadword: 'x'})]});
    expect(deleteWarning(withBoth, 's')).toMatch(/variants: kolor\./);
    expect(deleteWarning(withBoth, 'other')).toBeUndefined();
  });
  it('stays short', () => {
    const many = Array.from({length: 7}, (_, i) => link({variantEntryId: `${i}`, variantHeadword: `v${i}`}));
    expect(deleteWarning(entry({variants: many}))).toContain('v4, ….');
  });
});
