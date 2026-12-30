import {describe, expect, it} from 'vitest';
import {appLanguage, unlistedLanguageCode} from './new-dictionary';

describe('unlistedLanguageCode', () => {
  it.each([
    ['Sena', 'qaa-x-sena'],
    ['My Village', 'qaa-x-myvillag'],
    ['Kofán é', 'qaa-x-kofane'],
    ['ภาษา', 'qaa'],
    ['', 'qaa'],
    ['X', 'qaa'],
    ['Audio', 'qaa'],
    ['Emic', 'qaa'],
    ['Étic', 'qaa'],
  ])('%s gives %s', (name, code) => {
    expect(unlistedLanguageCode(name)).toBe(code);
  });
});

describe('appLanguage', () => {
  it('knows the languages of the app', () => {
    expect(appLanguage('fr')).toEqual({code: 'fr', name: 'Français'});
    expect(appLanguage('xx')).toBeUndefined();
  });
});
