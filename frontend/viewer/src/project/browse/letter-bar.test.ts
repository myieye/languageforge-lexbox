import {describe, expect, it} from 'vitest';
import {isUsefulLetterBar, letterLabels, letterOfRow} from './letter-bar';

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

describe('isUsefulLetterBar', () => {
  const letters = (count: number) => Array.from({length: count}, (_, index) => ({letter: `${index}`, index}));
  it.each([
    ['an alphabet, few words', 26, 40, true],
    ['two letters', 2, 400, false],
    ['a syllabary, many words', 230, 3000, true],
    ['Chinese, few words', 250, 400, false],
    ['Chinese, many words', 2000, 20000, false],
  ])('%s', (_, letterCount, entryCount, expected) => {
    expect(isUsefulLetterBar(letters(letterCount), entryCount)).toBe(expected);
  });
});

describe('letterOfRow', () => {
  const letters = [{letter: '', index: 0}, {letter: 'a', index: 3}, {letter: 'b', index: 9}];
  it.each([[0, 0], [2, 0], [3, 1], [8, 1], [9, 2], [500, 2]])('row %i is under letter %i', (row, letter) => {
    expect(letterOfRow(letters, row)).toBe(letter);
  });
});
