import {describe, expect, it} from 'vitest';
import {WritingSystemType} from '$lib/dotnet-types';
import {directionFor} from './text-direction';

const vernacular = (wsId: string) => directionFor({wsId, type: WritingSystemType.Vernacular});
const analysis = (wsId: string) => directionFor({wsId, type: WritingSystemType.Analysis});

describe('directionFor', () => {
  it.each(['ar', 'he', 'ur', 'fa-AF', 'dv', 'ckb', 'seh-Arab', 'ff-Adlm', 'qaa-Arab-x-kal', 'ar-x-dialect', 'ar-Arab-x-font', 'wo-Gara', 'AR'])(
    'is right-to-left for %s',
    (wsId) => {
      expect(vernacular(wsId)).toBe('rtl');
      expect(analysis(wsId)).toBe('rtl');
    },
  );

  it('knows ancient scripts, which are the default of e.g. Aramaic', () => {
    expect(analysis('arc')).toBe('rtl');
    expect(vernacular('phn')).toBe('rtl');
  });

  it.each(['ar-Latn', 'ar-fonipa', 'ar-fonipa-x-etic', 'seh-Latn', 'am-Ethi'])('is left-to-right for %s', (wsId) => {
    expect(vernacular(wsId)).toBe('ltr');
    expect(analysis(wsId)).toBe('ltr');
  });

  it('keeps a note in English left-to-right, also when it starts with an Arabic word', () => {
    expect(analysis('en')).toBe('ltr');
    expect(analysis('hi')).toBe('ltr');
  });

  it('leaves a vernacular without a script in its code to the text', () => {
    expect(vernacular('sw')).toBe('auto');
    expect(vernacular('seh')).toBe('auto');
  });

  it.each(['qaa-x-kal', 'x-kal', 'und', 'qaa-Qaaa-x-kala', 'ar-Zxxx-x-audio', '', 'not a code', 'default'])(
    'leaves the unclear code "%s" to the text',
    (wsId) => {
      expect(vernacular(wsId)).toBe('auto');
      expect(analysis(wsId)).toBe('auto');
    },
  );
});
