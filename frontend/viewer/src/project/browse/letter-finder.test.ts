import {describe, expect, it} from 'vitest';
import {letterLabels, letterOfRow, letterSize, sameOrNextLetter, thinOut} from './letter-finder';

function labels(letters: string, wsId?: string) {
  return letterLabels(letters.split(' ').map((letter, index) => ({letter: letter === '_' ? '' : letter, index})), wsId).join(' ');
}

describe('letterLabels', () => {
  it('capitalizes the first character only', () => {
    expect(labels('_ a B ng NGG é', 'seh')).toBe('# A B Ng Ngg É');
  });

  it('follows the rules of the language', () => {
    expect(labels('h ı i j', 'tr')).toBe('H I İ J');
  });

  it('never shows the same label for two letters', () => {
    expect(labels('h ı i j', 'en')).toBe('H ı i J');
  });

  it('leaves letters without a usable capital alone', () => {
    expect(labels('ა ß ක', 'en')).toBe('ა ß ක');
  });

  it('writes Korean consonants as a keyboard does', () => {
    // the sort gives the form that waits for a vowel, which fonts draw off-center
    expect(labels('\u1100 \u1101 \u1102 \u1112', 'ko')).toBe('ㄱ ㄲ ㄴ ㅎ');
  });

  it('copes with a writing system id that is no language tag', () => {
    expect(labels('a b', 'not_a_tag!')).toBe('A B');
    expect(labels('a b')).toBe('A B');
  });
});

describe('thinOut', () => {
  const letters = (count: number) => Array.from({length: count}, (_, index) => ({letter: `${index}`, index}));
  it('leaves an alphabet alone', () => {
    expect(thinOut(letters(100))).toHaveLength(100);
  });

  it.each([101, 239, 2000])('spreads what is left of %i letters over the whole list', count => {
    const thinned = thinOut(letters(count));
    expect(thinned.length).toBeGreaterThan(40);
    expect(thinned.length).toBeLessThanOrEqual(60);
    expect(thinned[0].index).toBe(0);
    expect(thinned.at(-1)!.index).toBeGreaterThanOrEqual(count - count / 40);
  });

  it('keeps the other letters beside many Chinese characters', () => {
    const kana = [...'あいうえお'];
    const kanji = Array.from({length: 600}, (_, i) => String.fromCodePoint(0x4e00 + i));
    const thinned = thinOut([...kana, ...kanji].map((letter, index) => ({letter, index}))).map(({letter}) => letter);
    expect(thinned.slice(0, 6)).toEqual([...kana, '一']);
    expect(thinned).toHaveLength(65);
  });
});

describe('sameOrNextLetter', () => {
  const at = (letters: string) => letters.split('').map((letter, index) => ({letter, index}));
  function pick(position: number, shown: string, now: string) {
    const cells = at(shown);
    return sameOrNextLetter(cells[position], cells, at(now))?.index;
  }
  it('finds the letter at its new place, in either case', () => {
    expect(pick(2, 'abcd', 'Cd')).toBe(0);
  });
  it('tells the sound A from the letter A', () => {
    expect(pick(0, 'ABAB', 'ABab')).toBe(0);
    expect(pick(2, 'ABAB', 'ABab')).toBe(2);
    // no word is left with the sound A
    expect(pick(2, 'ABAB', 'BAB')).toBe(1);
  });
  it('finds the letter A when a thinned out grid has no sound A', () => {
    const letters = at('ABA');
    expect(sameOrNextLetter(letters[2], letters.slice(1), letters)).toBe(letters[2]);
  });
  it('goes to the next letter when its words are gone, else to the last', () => {
    expect(pick(1, 'abcd', 'ad')).toBe(1);
    expect(pick(3, 'abcd', 'ab')).toBe(1);
    expect(pick(2, 'dcba', 'da')).toBe(1);
    expect(pick(1, 'abcd', '')).toBeUndefined();
  });
});

describe('letterSize', () => {
  it.each([['Ng\u0301', 'text-xl'], ['ก็', 'text-xl'], ['Ngb', 'text-base'], ['Ng\'wb', 'text-xs'], ['𞤀', 'text-xl']])('%s', (label, size) => {
    expect(letterSize(label)).toBe(size);
  });
});

describe('letterOfRow', () => {
  const letters = [{letter: '', index: 0}, {letter: 'a', index: 3}, {letter: 'b', index: 9}];
  it.each([[0, 0], [2, 0], [3, 1], [8, 1], [9, 2], [500, 2]])('row %i is under letter %i', (row, letter) => {
    expect(letterOfRow(letters, row)).toBe(letter);
  });
});
