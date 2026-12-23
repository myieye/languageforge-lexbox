import {describe, expect, it} from 'vitest';
import {newEntryFieldIds} from './entity-config';

describe('newEntryFieldIds', () => {
  it('is the short set the new word dialog starts with', () => {
    expect(newEntryFieldIds()).toEqual(['lexemeForm', 'citationForm', 'gloss', 'definition', 'partOfSpeechId']);
  });
});
