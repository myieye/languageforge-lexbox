import {describe, expect, it} from 'vitest';
import type {IReversalIndexRow} from '$lib/dotnet-types/generated-types/MiniLcm/Models/IReversalIndexRow';
import type {IReversalWord} from '$lib/dotnet-types/generated-types/MiniLcm/Models/IReversalWord';
import {firstWords, groupWords, subentriesToShow} from './reversal-row';

function row(text: string | undefined, ...subentries: IReversalIndexRow[]): IReversalIndexRow {
  return {id: text ?? 'none', text, words: [], subentries};
}

describe('groupWords', () => {
  it('lists an entry once, where its first sense is', () => {
    const words = [['a', '1'], ['b', '2'], ['a', '3']].map(([entryId, senseId]) => ({entryId, senseId}) as IReversalWord);
    expect(groupWords(words).map(g => [g.entryId, g.senses.map(s => s.senseId)])).toEqual([['a', ['1', '3']], ['b', ['2']]]);
  });
});

describe('firstWords', () => {
  it.each([[6, 6, 0], [7, 5, 2], [30, 5, 25]])('of %i shows %i and hides %i', (count, shown, hidden) => {
    const result = firstWords(Array.from({length: count}), false);
    expect([result.shown.length, result.hiddenCount]).toEqual([shown, hidden]);
    expect(firstWords(Array.from({length: count}), true).hiddenCount).toBe(0);
  });
});

describe('subentriesToShow', () => {
  const fruit = row('fruit', row('pear'), row('citrus', row('lime')), row(undefined));
  function shown(search: string, matchDiacritics = false) {
    return subentriesToShow(fruit, search, {matchDiacritics}).map(s => s.text);
  }

  it('shows all without a search, and when the entry itself matches', () => {
    expect(shown(' ')).toHaveLength(3);
    expect(shown('FRU')).toHaveLength(3);
  });
  it('shows only the subentries that match or hold a match', () => {
    expect(shown('lime')).toEqual(['citrus']);
    expect(shown('péar')).toEqual(['pear']);
  });
  it('shows all when nothing seems to match', () => {
    expect(shown('péar', true)).toHaveLength(3);
  });
});
