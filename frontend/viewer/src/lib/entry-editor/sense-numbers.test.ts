import {describe, expect, it} from 'vitest';
import {moveSenseTo, senseDepth, senseNumbers, senseSiblings} from './sense-numbers';

function parse(senses: string) {
  return senses.split(' ').filter(Boolean).map(s => s.split('<')).map(([id, parentSenseId]) => ({id, parentSenseId}));
}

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
    // the parent was deleted, and FieldWorks will give its subsenses to the one above
    ['a b<x c<a d', '1 1.1 1.2 2'],
    ['a b<x c<b d<x e<a f', '1 1.1 1.1.1 1.2 1.3 2'],
    ['a b<a c<x d<b e<y f<a', '1 1.1 1.1.1 1.1.2 1.2 1.3'],
    // loops
    ['a<a b<c c<b', '1 2 2.1'],
  ])('numbers "%s" as "%s"', (senses, expected) => {
    expect(senseNumbers(parse(senses)).join(' ')).toBe(expected);
  });
});

it('senseDepth counts the senses above', () => {
  expect([senseDepth('2'), senseDepth('2.1'), senseDepth('10.2.1')]).toEqual([0, 1, 2]);
});

describe('moveSenseTo', () => {
  const nested = 'a b<a c<b d<a e f<e g';
  it.each([
    // with its subsenses, past all of the other's
    [nested, 'a', 'aeg', 1, 'e f a b c d g'],
    [nested, 'a', 'aeg', 2, 'e f g a b c d'],
    [nested, 'g', 'aeg', 0, 'g a b c d e f'],
    [nested, 'g', 'aeg', 1, 'a b c d g e f'],
    // a subsense stays under its parent
    [nested, 'd', 'bd', 0, 'a d b c e f g'],
    [nested, 'b', 'bd', 1, 'a d b c e f g'],
    [nested, 'c', 'c', 0, 'a b c d e f g'],
    ['p a<p b<a c<a', 'c', 'bc', 0, 'p a c b'],
    // b's parent was deleted
    ['a b<x c<a d', 'c', 'bc', 0, 'a c b d'],
    ['a b<x c<a d', 'd', 'ad', 0, 'd a b c'],
    // x stands between a parent and its subsense, so that one is shown at the top level
    ['a b<a x c<a', 'c', 'axc', 0, 'c a b x'],
  ])('in "%s": %s is moved among %s to %i', (senses, id, siblings, to, expected) => {
    const list = parse(senses);
    const sense = list.find(s => s.id === id)!;
    expect(senseSiblings(list, sense).map(s => s.id).join('')).toBe(siblings);
    expect(moveSenseTo(list, sense, to).map(s => s.id).join(' ')).toBe(expected);
  });
});
