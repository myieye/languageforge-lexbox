import {describe, expect, it} from 'vitest';
import {linkText} from './link-name.svelte';

describe('linkText', () => {
  const entry = {headword: 'nyumba', homograph: '₂'};

  it('names the entry, then the sense by number, part of speech and gloss', () => {
    expect(linkText({...entry, senseNumber: 2, partOfSpeech: 'Noun', gloss: 'house'})).toBe('nyumba₂ (2 · Noun · house)');
  });

  it('leaves out what is missing, without stray dots or brackets', () => {
    expect(linkText({...entry, partOfSpeech: 'Noun', gloss: 'house'})).toBe('nyumba₂ (Noun · house)');
    expect(linkText({...entry, senseNumber: 2, gloss: 'house'})).toBe('nyumba₂ (2 · house)');
    expect(linkText({...entry, senseNumber: 2, partOfSpeech: 'Noun', gloss: ''})).toBe('nyumba₂ (2 · Noun)');
    expect(linkText({...entry, senseNumber: 2})).toBe('nyumba₂ (2)');
    expect(linkText(entry)).toBe('nyumba₂');
    expect(linkText({headword: 'nyumba', homograph: ''})).toBe('nyumba');
    expect(linkText({headword: '', senseNumber: 2, gloss: 'house'})).toBe('2 · house');
    expect(linkText({headword: undefined})).toBe('');
  });
});
