import {describe, expect, it} from 'vitest';

import cases from '../../../../../backend/FwLite/MiniLcm.Tests/AudioWritingSystemCases.json';
import {audioLabel, joinAudio, spokenForm, textLabels} from './join-audio';

const ws = (wsId: string) => ({wsId, isAudio: wsId.toLowerCase().includes('-zxxx-') && wsId.includes('audio')});

/** One line per row: "text", "text + audio" or "audio" */
function rows(...wsIds: string[]) {
  return joinAudio(wsIds.map(ws)).map(({ws, audio}) =>
    audio && audio.ws !== ws ? `${ws.wsId} + ${audio.ws.wsId}` : ws.wsId,
  );
}

// AudioWritingSystemsTests.cs reads the same file, so both rules stay the same
describe('shared cases', () => {
  it.each(Object.entries(cases.spokenForms))('spokenForm of %s is %s', (wsId, expected) => {
    expect(spokenForm(wsId)).toBe(expected);
  });

  it('spokenForm knows language extensions, which the backend refuses', () => {
    expect(spokenForm('zh-yue-Hant')).toBe('zh-yue');
  });

  it.each(cases.projects)('$name', ({writingSystems, rows: expected, missing}) => {
    expect(rows(...writingSystems)).toEqual(expected);
    // Every recording that the backend offers here belongs to a text
    const added = rows(...writingSystems, ...missing);
    for (const audio of missing) expect(added).not.toContain(audio);
  });

  it.each(Object.entries(cases.audioIds))('%s gets the recording %s', (text, audio) => {
    expect(rows(text, audio)).toEqual([`${text} + ${audio}`]);
  });
});

describe('joinAudio', () => {
  it('joins audio to the only text it belongs to', () => {
    expect(rows('seh', 'seh-Zxxx-x-audio', 'pt')).toEqual(['seh + seh-Zxxx-x-audio', 'pt']);
    expect(rows('seh-Zxxx-x-audio', 'pt', 'seh-Latn')).toEqual(['pt', 'seh-Latn + seh-Zxxx-x-audio']);
  });

  it('joins audio for several scripts to the first of them that is shown', () => {
    const all = ['sr-Zxxx-x-audio', 'en', 'sr-Latn', 'de', 'sr-Cyrl'];
    expect(rows(...all)).toEqual(['en', 'sr-Latn + sr-Zxxx-x-audio', 'de', 'sr-Cyrl']);
    expect(rows(...all.filter((code) => code !== 'sr-Latn'))).toEqual(['en', 'de', 'sr-Cyrl + sr-Zxxx-x-audio']);

    const audio = joinAudio(all.map(ws)).find((row) => row.audio)!.audio!;
    expect(audio.writtenAs.map(({wsId}) => wsId)).toEqual(['sr-Latn', 'sr-Cyrl']);
  });

  it('leaves regions, dialects and phonetic text alone', () => {
    expect(rows('seh-fonipa-x-etic', 'seh', 'seh-Zxxx-x-audio')).toEqual([
      'seh-fonipa-x-etic',
      'seh + seh-Zxxx-x-audio',
    ]);
    expect(rows('pt-BR', 'pt-Zxxx-x-audio')).toEqual(['pt-BR', 'pt-Zxxx-x-audio']);
    expect(rows('pt-Zxxx-BR-x-audio', 'pt', 'pt-BR')).toEqual(['pt', 'pt-BR + pt-Zxxx-BR-x-audio']);
    expect(rows('qaa-x-abc', 'qaa-Zxxx-x-xyz-audio')).toEqual(['qaa-x-abc', 'qaa-Zxxx-x-xyz-audio']);
  });

  it('keeps the rows of two recordings that fit the same text', () => {
    const all = ['seh', 'seh-Zxxx-x-var-audio', 'seh-x-var', 'seh-Zxxx-x-audio-var'];
    expect(rows(...all)).toEqual(['seh', 'seh-Zxxx-x-var-audio', 'seh-x-var', 'seh-Zxxx-x-audio-var']);
    // A view that hides one of them makes the other clear
    expect(rows(...all.slice(0, 3))).toEqual(['seh', 'seh-x-var + seh-Zxxx-x-var-audio']);
  });

  it('keeps the row of a recording whose text is hidden', () => {
    expect(rows('seh-Zxxx-x-audio')).toEqual(['seh-Zxxx-x-audio']);
    expect(rows('pt', 'seh-Zxxx-x-audio')).toEqual(['pt', 'seh-Zxxx-x-audio']);
    expect(rows('sr-Cyrl', 'sr-Zxxx-x-audio')).toEqual(['sr-Cyrl + sr-Zxxx-x-audio']);
  });

  it('shows every writing system exactly once, in every order', () => {
    const codes = ['sr', 'sr-Latn', 'sr-fonipa', 'pt-BR', 'sr-Zxxx-x-audio', 'pt-Zxxx-x-audio', 'sr-Zxxx-fonipa-x-audio'];
    for (let i = 0; i < 500; i++) {
      const shuffled = codes
        .filter(() => Math.random() < 0.8)
        .map((code) => ({code, order: Math.random()}))
        .sort((a, b) => a.order - b.order)
        .map(({code}) => ws(code));
      const result = joinAudio(shuffled);
      const shown = result.flatMap((row) => (row.kind === 'text' && row.audio ? [row.ws, row.audio.ws] : [row.ws]));
      expect(shown.map((x) => x.wsId).sort()).toEqual(shuffled.map((x) => x.wsId).sort());
      expect(result.filter((row) => row.kind === 'text').map((row) => row.ws)).toEqual(
        shuffled.filter((x) => !x.isAudio),
      );
      expect(result.every((row) => (row.kind === 'audio') === row.ws.isAudio)).toBe(true);
    }
  });
});

describe('audioLabel', () => {
  const recording = {...ws('sr-Zxxx-x-audio'), abbreviation: 'Aud'};
  const latin = {...ws('sr-Latn'), abbreviation: 'Lat'};
  const cyrillic = {...ws('sr-Cyrl'), abbreviation: 'Cyr'};

  it('names every text it belongs to', () => {
    expect(audioLabel({ws: recording, writtenAs: []})).toBe('Aud');
    expect(audioLabel({ws: recording, writtenAs: [latin]})).toBe('Lat');
    expect(audioLabel({ws: recording, writtenAs: [latin, cyrillic]})).toBe('Lat, Cyr');
  });
});

it('textLabels adds the codes when the abbreviations are the same', () => {
  const latin = {...ws('sr-Latn'), abbreviation: 'Ser'};
  expect(textLabels([latin, {...ws('sr-Cyrl'), abbreviation: 'Cyr'}])).toBe('Ser, Cyr');
  expect(textLabels([latin, {...ws('sr'), abbreviation: 'Ser'}])).toBe('Ser (sr-Latn), Ser (sr)');
});
