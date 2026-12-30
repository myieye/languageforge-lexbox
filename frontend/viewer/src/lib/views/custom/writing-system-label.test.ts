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

  it('uses the code for those with the same name and abbreviation', () => {
    const all = [sena, ipa, english];
    expect(all.map(ws => writingSystemLabel(ws, all))).toEqual(['Sena (seh)', 'Sena (seh-fonipa-x-etic)', 'English (Eng)']);
  });
});
