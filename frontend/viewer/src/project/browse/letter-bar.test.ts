import {describe, expect, it} from 'vitest';
import {letterLabels, letterOfRow} from './letter-bar';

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

  it('copes with a writing system id that is no language tag', () => {
    expect(labels('a b', 'not_a_tag!')).toBe('A B');
    expect(labels('a b')).toBe('A B');
  });
});

describe('letterOfRow', () => {
  const letters = [{letter: '', index: 0}, {letter: 'a', index: 3}, {letter: 'b', index: 9}];
  it.each([[0, 0], [2, 0], [3, 1], [8, 1], [9, 2], [500, 2]])('row %i is under letter %i', (row, letter) => {
    expect(letterOfRow(letters, row)).toBe(letter);
  });
});
