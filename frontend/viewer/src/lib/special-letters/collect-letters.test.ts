import {describe, expect, it} from 'vitest';
import {MARK_BASE, collectLetters, lettersIn, textToInsert, toCapital} from './collect-letters';

const mark = (combining: string) => MARK_BASE + combining;
const ACUTE = '\u0301';

describe('collectLetters', () => {
  it('finds hooked letters, in alphabetical order and in lower case', () => {
    expect(collectLetters(['ƙasa', 'Ƙofa', 'ɓera', 'ɓata', 'Ɗaki', 'ɗaya', 'gida'])).toEqual(['ɓ', 'ɗ', 'ƙ']);
  });

  it('has nothing to offer when a keyboard has every letter', () => {
    expect(collectLetters(["ng'ombe", 'ng-ali', "ng'oma"])).toEqual([]);
    expect(collectLetters([])).toEqual([]);
  });

  it('leaves out a letter that only one word uses', () => {
    expect(collectLetters(['ŋa', 'ŋu', 'ɲaɲa'])).toEqual(['ŋ']);
  });

  it('offers a whole letter when its mark is on one or two letters', () => {
    expect(collectLetters(['niño', 'año', 'más', 'papá'])).toEqual(['á', 'ñ']);
  });

  it('offers the mark itself, after the letters, when many letters carry it', () => {
    const words = ['bá', 'dá', 'bé', 'dé', 'bí', 'dí', 'ɔ́ba', 'ɔ́da'];
    expect(collectLetters(words)).toEqual(['ɔ', mark(ACUTE)]);
  });

  it.each(['NFC', 'NFD'])('gives the same letters for %s', (form) => {
    const words = ['bế', 'dế', 'bá', 'dá', 'bó', 'dó', 'ươ', 'mươi'].map((word) => word.normalize(form));
    expect(collectLetters(words)).toEqual(['ê', 'ơ', 'ư', mark(ACUTE)]);
  });

  it('knows what Russian and Arabic keyboards have', () => {
    expect(collectLetters(['мой', 'твой', 'ёлка', 'ёж', 'өй', 'өнүм', 'үч'])).toEqual(['ө', 'ү']);
    expect(collectLetters(['أب', 'أخ', 'كتاب', 'كلب', 'ڭا', 'ڭو', '۱۲', '۱۲'])).toEqual(['ڭ']);
  });

  it('offers nothing for scripts that need a keyboard of their own', () => {
    expect(collectLetters(['กา', 'กิน', 'ปลา', 'அம்மா', 'அப்பா', 'ሰላም', 'ሰው'])).toEqual([]);
  });

  it('counts apostrophes that are not on the keyboard as letters', () => {
    expect(collectLetters(['naʼa', 'yaʼat', 'kuˀ', 'paˀ', 'ma’a', 'na’a'])).toEqual(['’', 'ʼ', 'ˀ'].sort((a, b) => a.localeCompare(b)));
  });

  it('keeps the most used letters when there are very many', () => {
    const alphabet = Array.from({length: 40}, (_, i) => String.fromCodePoint(0x0250 + i));
    const words = alphabet.flatMap((letter, i) => Array.from({length: i + 2}, () => letter));
    const letters = collectLetters(words);
    expect(letters).toHaveLength(24);
    expect(letters).toContain(alphabet[39]);
    expect(letters).not.toContain(alphabet[0]);
  });
});

it('inserts a mark without its circle', () => {
  expect(textToInsert(mark(ACUTE))).toBe(ACUTE);
  expect(textToInsert('ŋ')).toBe('ŋ');
});

it('makes capitals, also for tags that JavaScript rejects', () => {
  expect(toCapital('ɓ', 'ha')).toBe('Ɓ');
  expect(toCapital('ŋ', 'x-not_a_tag')).toBe('Ŋ');
});

it('recognizes typed letters however they are composed', () => {
  const letters = ['ơ', 'ư', mark(ACUTE)];
  expect(lettersIn('Ớ', letters)).toEqual(['ơ', mark(ACUTE)]);
  expect(lettersIn('o', letters)).toEqual([]);
});
