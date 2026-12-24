import {describe, expect, it} from 'vitest';
import {toggleTypes, typeSelection} from './change-type-selection';

const all = ['a1', 'a2', 'b1'];

describe('typeSelection', () => {
  it('has three states', () => {
    expect(typeSelection([], ['a1', 'a2'])).toEqual({count: 0, state: false});
    expect(typeSelection(['a1', 'b1'], ['a1', 'a2'])).toEqual({count: 1, state: 'some'});
    expect(typeSelection(['a1', 'a2'], ['a1', 'a2'])).toEqual({count: 2, state: true});
  });
});

describe('toggleTypes', () => {
  it('ticks and unticks one type', () => {
    expect(toggleTypes([], ['a1'], all)).toEqual(['a1']);
    expect(toggleTypes(['a1', 'b1'], ['a1'], all)).toEqual(['b1']);
  });

  it('completes a partly ticked group before it unticks it', () => {
    expect(toggleTypes(['a1'], ['a1', 'a2'], all)).toEqual(['a1', 'a2']);
    expect(toggleTypes(['a1', 'a2'], ['a1', 'a2'], all)).toEqual([]);
  });

  it('keeps ticks outside the rows it was given, such as ones a search hides', () => {
    expect(toggleTypes(['b1'], ['a1'], all)).toEqual(['b1', 'a1']);
  });

  it('is no filter once everything is ticked', () => {
    expect(toggleTypes(['a1', 'a2'], ['b1'], all)).toEqual([]);
  });
});
