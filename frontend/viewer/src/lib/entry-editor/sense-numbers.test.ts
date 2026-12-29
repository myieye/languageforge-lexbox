import {describe, expect, it} from 'vitest';
import {senseDepth, senseNumbers} from './sense-numbers';

describe('senseNumbers', () => {
  // the same cases as in SenseNumbersTests.cs: "b<a" is the sense b with the parent a
  it.each([
    ['', ''],
    ['a b c', '1 2 3'],
    ['a b<a c<b d<a e', '1 1.1 1.1.1 1.2 2'],
    // the parent was deleted, or moved below its subsense
    ['a b<x c', '1 2 3'],
    ['b<a c<b a d<a', '1 1.1 2 2.1'],
    // another sense stands between the parent and its subsense
    ['a b<a x c<a', '1 1.1 2 3'],
    // loops
    ['a<a b<c c<b', '1 2 2.1'],
  ])('numbers "%s" as "%s"', (senses, expected) => {
    const list = senses.split(' ').filter(Boolean).map(s => s.split('<')).map(([id, parentSenseId]) => ({id, parentSenseId}));
    expect(senseNumbers(list).join(' ')).toBe(expected);
  });
});

it('senseDepth counts the senses above', () => {
  expect([senseDepth('2'), senseDepth('2.1'), senseDepth('10.2.1')]).toEqual([0, 1, 2]);
});
