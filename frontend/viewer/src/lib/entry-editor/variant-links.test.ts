import {describe, expect, it} from 'vitest';
import type {IEntry, IVariant} from '$lib/dotnet-types';
import {defaultEntry} from '$lib/utils';
import {deleteWarning, isVariant, mainHeadwords, variantKey} from './variant-links';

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
