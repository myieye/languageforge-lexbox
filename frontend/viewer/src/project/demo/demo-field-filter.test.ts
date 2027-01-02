import {describe, expect, it} from 'vitest';
import type {IEntry} from '$lib/dotnet-types';
import {emptyFilterClause, fieldFilterClause} from '../browse/filter/field-filter';
import {demoFieldFilter, splitClauses} from './demo-field-filter';

const rich = (texts: Record<string, string>) => Object.fromEntries(Object.entries(texts).map(([ws, text]) => [ws, {spans: [{text, ws}]}]));
const entry = {
  lexemeForm: {seh: 'nyumba'},
  note: rich({en: 'a (b), c|d'}),
  senses: [
    {gloss: {en: 'house'}, definition: rich({en: 'where people live', pt: 'casa'}), exampleSentences: [{sentence: rich({seh: 'nyumba yanga'}), translations: [{text: rich({en: 'my house'})}, {text: rich({en: 'house my'})}]}, {sentence: rich({seh: 'nyumba'}), translations: []}]},
    {gloss: {pt: 'lar'}, definition: {}, exampleSentences: []},
  ],
} as unknown as IEntry;

// The same cases as the backend's TextFieldFilterTestsBase
describe('demoFieldFilter', () => {
  it.each([
    [fieldFilterClause('senses.definition', ['en', 'pt'], 'contains', 'CÁS', false), true],
    [fieldFilterClause('senses.definition', ['en', 'pt'], 'contains', 'CÁS', true), false],
    [fieldFilterClause('senses.definition', ['en'], 'starts-with', 'people', false), false],
    [fieldFilterClause('senses.definition', ['en'], 'ends-with', 'live', false), true],
    [fieldFilterClause('senses.definition', ['en'], 'equals', 'where people', false), false],
    [fieldFilterClause('senses.definition', ['en', 'pt'], 'equals', 'casa', false), true],
    [fieldFilterClause('senses.exampleSentences.translations.text', ['en'], 'equals', 'house my', false), true],
    [fieldFilterClause('note', ['en'], 'contains', '(b), c|', false), true],
    [emptyFilterClause('senses.gloss', ['en', 'pt'], 'empty'), false],
    [emptyFilterClause('senses.gloss', ['en'], 'empty'), true],
    [emptyFilterClause('senses.definition', ['en', 'pt'], 'empty'), true],
    [emptyFilterClause('senses.definition', ['en', 'pt'], 'not-empty'), true],
    [emptyFilterClause('senses.exampleSentences.sentence', ['seh'], 'empty'), false],
    [emptyFilterClause('senses.exampleSentences.translations.text', ['en'], 'empty'), true],
  ])('%s', (clause, matches) => {
    expect(demoFieldFilter(clause)?.(entry)).toBe(matches);
  });

  it('answers the filter of a task, and counts only examples with a sentence', () => {
    const missing = {'Senses.ExampleSentences=null': (e: IEntry) => e.senses.length > 1};
    const written = {...entry, senses: [{exampleSentences: [{sentence: rich({seh: 'nyumba'}), translations: []}, {sentence: rich({seh: ' '}), translations: []}, {sentence: {}, translations: []}]}]} as unknown as IEntry;
    const task = 'Senses.ExampleSentences=null|Senses.ExampleSentences.ExistingSentence[seh]=';
    expect(demoFieldFilter(task, missing)?.(entry)).toBe(true);
    expect(demoFieldFilter(task, missing)?.(written)).toBe(false);
    expect(demoFieldFilter('Senses.ExampleSentences.ExistingSentence[pt]=')?.(written)).toBe(true);
    expect(demoFieldFilter('Senses.ExampleSentences.SentenceTranslation[en]=')?.(written)).toBe(true);
  });

  it('knows no other clause', () => {
    expect(demoFieldFilter('Senses.PartOfSpeechId=noun')).toBeUndefined();
    expect(demoFieldFilter('(MorphType=Stem|MorphType=Root)')).toBeUndefined();
  });

  it('splits at commas, but not at those of a value', () => {
    expect(splitClauses('(note[en]#di*a\\,b), Senses=null, note[en]=a\\\\,Senses=null')).toEqual(['(note[en]#di*a\\,b)', 'Senses=null', 'note[en]=a\\\\', 'Senses=null']);
  });
});
