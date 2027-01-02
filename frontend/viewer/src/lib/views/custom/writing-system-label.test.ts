import {describe, expect, it} from 'vitest';

import {writingSystemLabel} from './writing-system-label';

describe('writingSystemLabel', () => {
  const sena = {wsId: 'seh', name: 'Sena', abbreviation: 'Sen'};
  const ipa = {wsId: 'seh-fonipa-x-etic', name: 'Sena', abbreviation: 'Sen'};
  const english = {wsId: 'en', name: 'English', abbreviation: 'Eng'};

  it('uses the abbreviation if that tells them apart', () => {
    const all = [sena, {...ipa, abbreviation: 'IPA'}, english];
    expect(all.map(ws => writingSystemLabel(ws, all))).toEqual(['Sena (Sen)', 'Sena (IPA)', 'English (Eng)']);
  });

  it('adds the code to those with the same name and abbreviation', () => {
    const all = [sena, ipa, english];
    expect(all.map(ws => writingSystemLabel(ws, all))).toEqual(['Sena (Sen, seh)', 'Sena (Sen, seh-fonipa-x-etic)', 'English (Eng)']);
  });

  it('is unique when an abbreviation is the code of another one', () => {
    const all = [sena, ipa, {wsId: 'seh-x-old', name: 'Sena', abbreviation: 'seh'}];
    expect(new Set(all.map(ws => writingSystemLabel(ws, all))).size).toBe(3);
  });
});
