import {describe, expect, it} from 'vitest';
import {MorphTypeKind as K, type IComplexFormComponent} from '$lib/dotnet-types';
import {morphTypeChangeProblem} from './morph-type-change';

function problem(from: K, to: K, components: IComplexFormComponent[] = []) {
  return morphTypeChangeProblem({morphType: from, components}, to);
}

describe('morphTypeChangeProblem', () => {
  it.each([
    [K.Stem, K.Phrase], [K.Phrase, K.Root], [K.Root, K.BoundStem], [K.Particle, K.Enclitic],
    [K.Prefix, K.Suffix], [K.Infix, K.SuffixingInterfix], [K.Simulfix, K.Suprafix],
    [K.Circumfix, K.Circumfix], [K.Unknown, K.Unknown], [K.Unknown, K.Stem],
  ])('allows %s to %s', (from, to) => {
    expect(problem(from, to)).toBeUndefined();
  });

  it.each([
    [K.Stem, K.Suffix], [K.Prefix, K.Proclitic], [K.Suffix, K.Circumfix], [K.Circumfix, K.Suffix],
    [K.Stem, K.Unknown], [K.Unknown, K.Suffix], [K.Unknown, K.Circumfix],
  ])('does not allow %s to %s', (from, to) => {
    expect(problem(from, to)).toBe('unsupported');
  });

  it('does not allow a root with components', () => {
    const components = [{} as IComplexFormComponent];
    expect(problem(K.Stem, K.Root, components)).toBe('hasComponents');
    expect(problem(K.Stem, K.BoundRoot, components)).toBe('hasComponents');
    expect(problem(K.Root, K.Root, components)).toBeUndefined();
    expect(problem(K.Stem, K.Phrase, components)).toBeUndefined();
    expect(problem(K.Suffix, K.Root, components)).toBe('unsupported');
  });

  it('does not switch between bound and unbound beside allomorphs', () => {
    const withAllomorphs = (from: K, to: K) => morphTypeChangeProblem({morphType: from, components: []}, to, true);
    expect(withAllomorphs(K.Stem, K.BoundStem)).toBe('hasAllomorphs');
    expect(withAllomorphs(K.BoundRoot, K.Stem)).toBe('hasAllomorphs');
    expect(withAllomorphs(K.Stem, K.Root)).toBeUndefined();
    expect(withAllomorphs(K.BoundStem, K.BoundRoot)).toBeUndefined();
    expect(problem(K.Stem, K.BoundStem)).toBeUndefined();
  });
});
