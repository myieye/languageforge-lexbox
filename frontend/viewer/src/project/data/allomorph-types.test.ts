import {describe, expect, it} from 'vitest';
import {MorphTypeKind, type IComplexFormComponent} from '$lib/dotnet-types';
import {allomorphTypes, isSameAllomorph} from './allomorph-types';

const components = [{} as IComplexFormComponent];

describe('allomorphTypes', () => {
  it('offers roots only without components', () => {
    expect(allomorphTypes({morphType: MorphTypeKind.Root, components: []})).toContain(MorphTypeKind.Root);
    expect(allomorphTypes({morphType: MorphTypeKind.Root, components})).toEqual([MorphTypeKind.Stem, MorphTypeKind.BoundStem]);
  });

  it('offers the halves of a circumfix, and nothing for types that need more than a text', () => {
    expect(allomorphTypes({morphType: MorphTypeKind.Circumfix, components: []})).toEqual([MorphTypeKind.Prefix, MorphTypeKind.Suffix]);
    for (const morphType of [MorphTypeKind.Infix, MorphTypeKind.Simulfix, MorphTypeKind.Suprafix, MorphTypeKind.Unknown, MorphTypeKind.DiscontiguousPhrase]) {
      expect(allomorphTypes({morphType, components: []})).toEqual([]);
    }
  });
});

describe('isSameAllomorph', () => {
  const morphType = MorphTypeKind.Stem;
  it.each([
    [{en: 'a'}, {en: 'a'}, true],
    [{en: 'caf\u00e9'}, {en: 'cafe\u0301'}, true],
    [{en: 'a', fr: 'b'}, {en: 'a'}, true],
    [{en: 'a', fr: 'b'}, {en: 'a', fr: 'c'}, false],
    [{en: 'a'}, {fr: 'a'}, false],
    [{}, {}, false],
  ])('%j and %j: %s', (a, b, same) => {
    expect(isSameAllomorph({form: a, morphType}, {form: b, morphType})).toBe(same);
  });

  it('differs by morph type', () => {
    expect(isSameAllomorph({form: {en: 'a'}, morphType}, {form: {en: 'a'}, morphType: MorphTypeKind.BoundStem})).toBe(false);
  });
});
