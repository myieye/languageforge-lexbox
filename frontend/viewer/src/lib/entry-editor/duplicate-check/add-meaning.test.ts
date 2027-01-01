import {MorphTypeKind, type IEntry, type IPublication, type IRichString, type ISense} from '$lib/dotnet-types';
import {defaultEntry, defaultExampleSentence, defaultSense} from '$lib/utils';
import {describe, expect, it} from 'vitest';
import {knownGloss, leftOut, senseForEntry} from './add-meaning';

const AUDIO = 'seh-Zxxx-x-audio';
const rich = (text: string): IRichString => ({spans: [{ws: 'en', text}]});
const publication = (id: string) => ({id, name: {en: id}}) as unknown as IPublication;
const writingSystems = {headword: (entry: {citationForm: Record<string, string>, lexemeForm: Record<string, string>, morphType: string}, ws?: string) =>
  entry.citationForm[ws!] || (entry.morphType === 'Suffix' ? '-' : '') + (entry.lexemeForm[ws!] ?? '')};

function lost(typed: Partial<IEntry>, existing: Partial<IEntry>, main?: string) {
  return leftOut({...defaultEntry(), ...typed}, {...defaultEntry(), ...existing}, writingSystems, main);
}

describe('leftOut', () => {
  it('is empty when the existing word has the same forms', () => {
    expect(lost({lexemeForm: {seh: 'nyumba '}}, {lexemeForm: {seh: 'nyumba'}})).toEqual([]);
    // however the accent is encoded
    expect(lost({lexemeForm: {seh: 'caf\u00e9'}}, {lexemeForm: {seh: 'cafe\u0301'}})).toEqual([]);
  });

  it('knows a form that the existing word shows in another field', () => {
    expect(lost({lexemeForm: {seh: 'nyumba'}}, {lexemeForm: {seh: 'umba'}, citationForm: {seh: 'nyumba'}})).toEqual([]);
    expect(lost({citationForm: {seh: '-ed'}, morphType: MorphTypeKind.Suffix}, {lexemeForm: {seh: 'ed'}, morphType: MorphTypeKind.Suffix})).toEqual([]);
  });

  it('lists a word that is only similar, and every other writing system', () => {
    expect(lost({lexemeForm: {seh: 'nyumb', por: 'casa', fr: ''}}, {lexemeForm: {seh: 'nyumba'}})).toEqual([
      {field: 'lexemeForm', wsId: 'seh', text: 'nyumb'},
      {field: 'lexemeForm', wsId: 'por', text: 'casa'},
    ]);
  });

  it('lists texts in custom fields that the existing word does not have', () => {
    const customFields = (texts: Record<string, string>) => ({texts: {region: Object.fromEntries(Object.entries(texts).map(([ws, text]) => [ws, rich(text)]))}});
    expect(lost({customFields: customFields({en: 'river', pt: 'rio'})}, {customFields: customFields({en: 'river'})})).toEqual([
      {field: 'customField', fieldId: 'custom-region', wsId: 'pt', text: 'rio'},
    ]);
    expect(lost({customFields: customFields({en: 'river'})}, {customFields: undefined})).toHaveLength(1);
  });

  it('lists Display as, literal meaning, note and recordings, also where the existing word has something else', () => {
    expect(lost(
      {citationForm: {seh: 'nyumbani'}, literalMeaning: {en: rich('shelter')}, note: {en: rich('ask')}, lexemeForm: {[AUDIO]: 'sil-media://2'}},
      {lexemeForm: {seh: 'nyumba', [AUDIO]: 'sil-media://1'}, note: {en: rich('other')}},
    )).toEqual([
      {field: 'lexemeForm', wsId: AUDIO, text: 'sil-media://2'},
      {field: 'citationForm', wsId: 'seh', text: 'nyumbani'},
      {field: 'literalMeaning', wsId: 'en', text: 'shelter'},
      {field: 'note', wsId: 'en', text: 'ask'},
    ]);
  });

  it('lists a morph type and a publication that were chosen, not what every new word gets', () => {
    expect(lost({morphType: MorphTypeKind.Suffix}, {})).toEqual([{field: 'morphType'}]);
    expect(lost({}, {morphType: MorphTypeKind.Root})).toEqual([]);
    // a word that is added to an affix
    expect(lost({}, {morphType: MorphTypeKind.Suffix})).toEqual([{field: 'morphType'}]);
    expect(lost({publishIn: [publication('main'), publication('school'), publication('web')]}, {publishIn: [publication('web')]}, 'main'))
      .toEqual([{field: 'publishIn', publicationIds: ['school']}]);
  });
});

describe('knownGloss', () => {
  const senses = [{...defaultSense('e'), gloss: {en: 'house', pt: 'casa'}}];
  it('finds the same gloss in the same writing system', () => {
    expect(knownGloss({gloss: {en: 'home', pt: ' casa '}}, senses)).toBe('casa');
  });
  it('ignores other glosses, other writing systems, blanks and recordings', () => {
    expect(knownGloss({gloss: {en: 'casa', pt: ''}}, senses)).toBeUndefined();
    expect(knownGloss(undefined, senses)).toBeUndefined();
    expect(knownGloss({gloss: {[AUDIO]: 'x'}}, [{...defaultSense('e'), gloss: {[AUDIO]: 'x'}}])).toBeUndefined();
  });
});

it('takes everything of the meaning along, under new ids', () => {
  const sense: ISense = {
    ...defaultSense('typed'), gloss: {en: 'house', 'en-Zxxx-x-audio': 'sil-media://1'}, definition: {en: rich('a building')}, partOfSpeechId: 'noun',
    semanticDomains: [{id: 'd'} as ISense['semanticDomains'][number]], pictures: [{id: 'p'} as ISense['pictures'][number]],
  };
  sense.exampleSentences = [{...defaultExampleSentence(sense.id), sentence: {seh: rich('nyumba yangu')}}];
  const moved = senseForEntry(sense, 'existing');
  expect(moved).toEqual({
    ...sense, id: moved.id, entryId: 'existing',
    exampleSentences: [{...sense.exampleSentences[0], id: moved.exampleSentences[0].id, senseId: moved.id}],
  });
  expect(moved.id).not.toBe(sense.id);
});
