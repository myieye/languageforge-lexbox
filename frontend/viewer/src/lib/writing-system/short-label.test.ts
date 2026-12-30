import {describe, expect, it} from 'vitest';
import {shortLabel} from './short-label';

const ws = (wsId: string, abbreviation: string, isAudio = false) => ({wsId, abbreviation, isAudio});

describe('shortLabel', () => {
  it('is the abbreviation', () => {
    expect(shortLabel(ws('seh', 'Sen'), [ws('seh', 'Sen'), ws('en', 'Eng')])).toBe('Sen');
  });

  it('has the code when two texts have the same abbreviation', () => {
    const all = [ws('seh', 'Sen'), ws('seh-fonipa-x-etic', 'Sen'), ws('pt', 'Por')];
    expect(all.map(one => shortLabel(one, all))).toEqual(['Sen (seh)', 'Sen (seh-fonipa-x-etic)', 'Por']);
  });

  it('ignores the recordings of a text', () => {
    const all = [ws('de', 'Deu'), ws('de-Zxxx-x-audio', 'Deu', true)];
    expect(all.map(one => shortLabel(one, all))).toEqual(['Deu', 'Deu']);
  });
});
