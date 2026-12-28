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
  it('finds the letter at its new place, in either case', () => {
    expect(sameOrNextLetter('c', at('abcd'), at('Cd'))).toEqual({letter: 'C', index: 0});
  });
  it('tells the sound A from the letter a', () => {
    expect(sameOrNextLetter('a', at('ABab'), at('ABab'))).toEqual({letter: 'a', index: 2});
  });
  it('goes to the next letter when its words are gone, else to the last', () => {
    expect(sameOrNextLetter('b', at('abcd'), at('ad'))).toEqual({letter: 'd', index: 1});
    expect(sameOrNextLetter('d', at('abcd'), at('ab'))).toEqual({letter: 'b', index: 1});
    expect(sameOrNextLetter('b', at('dcba'), at('da'))).toEqual({letter: 'a', index: 1});
    expect(sameOrNextLetter('b', at('abcd'), [])).toBeUndefined();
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
