import {describe, expect, it} from 'vitest';
import {MorphTypeKind, type IEntry, type IWritingSystem} from '$lib/dotnet-types';
import type {DuplicateCheckWritingSystems} from '$lib/entry-editor/duplicate-check/duplicate-check';
import {getMergeQueries, rankMergeCandidates} from './merge-candidates';

const writingSystems: DuplicateCheckWritingSystems = {
  vernacularNoAudio: [{wsId: 'seh'} as IWritingSystem],
  analysisNoAudio: [{wsId: 'en'} as IWritingSystem],
  headword: (entry, wsId = 'seh') => entry.citationForm[wsId] || entry.lexemeForm[wsId] || '',
};
function word(id: string, form: string, ...glosses: string[]): IEntry {
  return {id, lexemeForm: {seh: form}, citationForm: {}, morphType: MorphTypeKind.Stem, senses: glosses.map(gloss => ({gloss: {en: gloss}}))} as unknown as IEntry;
}

describe('candidates for a merge', () => {
  const entry = word('1', 'nyumba', 'house', 'home', 'House');

  it('looks for the glosses of every meaning, each once', () => {
    const queries = getMergeQueries(entry, writingSystems);
    expect(queries.vernacular.map(query => query.exact)).toEqual(['nyumba']);
    expect(queries.analysis.map(query => query.bare)).toEqual(['house', 'home']);
  });

  it('puts homographs first, then other spellings, similar words and the same meaning, and leaves out the word itself', () => {
    const others = [word('meaning', 'cabana', 'home'), word('similar', 'nyumbazi', 'x'), word('accent', 'Nyúmba', 'x'), entry, word('homograph', 'nyumba', 'x')];
    const result = rankMergeCandidates(entry, [others, others], getMergeQueries(entry, writingSystems), writingSystems);
    expect(result.map(({entry: {id}, kind}) => [id, kind])).toEqual([
      ['homograph', 'same-word'], ['accent', 'spelling'], ['similar', 'similar-word'], ['meaning', 'same-meaning'],
    ]);
  });
});
