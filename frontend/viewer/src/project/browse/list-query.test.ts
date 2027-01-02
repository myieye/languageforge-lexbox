import {describe, expect, it} from 'vitest';
import {ViewBase, type IPartOfSpeech, type IPublication, type ISemanticDomain} from '$lib/dotnet-types';
import {MorphTypeKind} from '$lib/dotnet-types/generated-types/MiniLcm/Models/MorphTypeKind';
import {clearedFilters, hasUserFilters, morphTypesOf, noFilters, toGridifyFilter, type ListFilters} from './list-query';
import type {CustomField} from '$lib/views/custom-fields';

function customField(id: string, entity: CustomField['entity']): CustomField {
  return {fieldId: `custom-${id}`, id, entity, label: id, name: id, single: false, ws: 'analysis', valuesAreSynced: true};
}
const context = {
  customFields: [customField('a1', 'entry'), customField('b2', 'sense'), customField('c3', 'example')],
  base: ViewBase.FieldWorks,
  matchDiacritics: false,
  wsIds: (selection: string) => selection.startsWith('vernacular') ? ['seh', 'pt'] : ['en'],
};
const lite = {...context, base: ViewBase.FwLite};

describe('toGridifyFilter', () => {
  it('is undefined when nothing narrows the list', () => {
    expect(toGridifyFilter(noFilters(), context)).toBeUndefined();
    expect(hasUserFilters(noFilters(), context)).toBe(false);
  });

  it.each<[Partial<ListFilters>, string]>([
    [{missing: 'semanticDomains'}, 'Senses.SemanticDomains=null'],
    [{missing: 'partOfSpeech'}, 'Senses.PartOfSpeechId='],
    [{missing: 'publication'}, 'PublishIn=null'],
    [{missing: 'senses'}, 'Senses=null'],
    [{missing: 'examples'}, 'Senses.ExampleSentences=null'],
    [{missing: 'translations'}, 'senses.exampleSentences.translations.text[en]='],
    [{missing: 'pictures'}, 'Senses.Pictures=null'],
    [{comments: 'any'}, 'CommentThreads!=null'],
    [{comments: 'unread'}, 'UnreadComments!=null'],
    [{comments: 'unresolved'}, 'OpenCommentThreads!=null'],
    [{semanticDomain: {code: '1.2'} as ISemanticDomain}, 'Senses.SemanticDomains.Code=1.2'],
    [{semanticDomain: {code: '1.2'} as ISemanticDomain, includeSubDomains: true}, 'Senses.SemanticDomains.Code^1.2'],
    [{semanticDomain: {id: 'no-code', code: ''} as ISemanticDomain, includeSubDomains: true}, 'Senses.SemanticDomains.Id=no-code'],
    [{partOfSpeech: {id: 'noun'} as IPartOfSpeech}, 'Senses.PartOfSpeechId=noun'],
    [{publication: {id: 'main'} as IPublication}, 'PublishIn.Id=main'],
    [{fieldText: 'ab'}, '(lexemeForm[seh pt]#di*ab)'],
    [{fieldText: 'ab', fieldWs: ['pt'], fieldOp: 'equals'}, '(lexemeForm[pt]#=ab)'],
    [{fieldText: 'ab', field: 'senses.gloss'}, '(senses.gloss[en]#di*ab)'],
    [{fieldText: 'ab', field: 'senses.definition', fieldOp: 'starts-with'}, '(senses.definition[en]#di^ab)'],
    [{fieldText: 'ab', field: 'senses.exampleSentences.sentence', fieldOp: 'ends-with'}, '(senses.exampleSentences.sentence[seh pt]#di$ab)'],
    [{fieldText: 'ab', field: 'senses.exampleSentences.translations.text', fieldOp: 'equals'}, '(senses.exampleSentences.translations.text[en]#=ab)'],
    [{fieldText: 'ab', field: 'note'}, '(note[en]#di*ab)'],
    [{fieldOp: 'empty'}, 'lexemeForm[seh pt]='],
    [{field: 'senses.exampleSentences.sentence', fieldOp: 'empty', fieldText: 'left over'}, 'senses.exampleSentences.sentence[seh pt]='],
    [{field: 'senses.exampleSentences.sentence', fieldOp: 'not-empty', fieldWs: ['pt']}, 'senses.exampleSentences.sentence[pt]!='],
    [{field: 'custom-a1', fieldText: 'a,b'}, '(CustomFields[a1]#di*a\\,b)'],
    [{field: 'custom-b2', fieldOp: 'empty'}, 'Senses.CustomFields[b2]='],
    [{field: 'custom-c3', fieldOp: 'not-empty', fieldText: 'left over'}, 'Senses.ExampleSentences.CustomFields[c3]!='],
    [{morphTypes: {base: ViewBase.FieldWorks, filter: [MorphTypeKind.Suffix, MorphTypeKind.Prefix]}}, '(MorphType=Suffix|MorphType=Prefix)'],
  ])('%j', (filters, expected) => {
    expect(toGridifyFilter({...noFilters(), ...filters}, context)).toBe(expected);
    expect(hasUserFilters({...noFilters(), ...filters}, context)).toBe(true);
  });

  it('leaves out what the list asks for beside it, but counts it as a filter to clear', () => {
    const filters: ListFilters = {...noFilters(), needsReview: true};
    expect(toGridifyFilter(filters, context)).toBeUndefined();
    expect(hasUserFilters(filters, context)).toBe(true);
    expect(hasUserFilters(clearedFilters(filters), context)).toBe(false);
  });

  it('joins several filters and is the same after a save and a load', () => {
    const filters: ListFilters = {...noFilters(), missing: 'examples', fieldText: 'a,b', publication: {id: 'main'} as IPublication};
    const expected = 'Senses.ExampleSentences=null, (lexemeForm[seh pt]#di*a\\,b), PublishIn.Id=main';
    expect(toGridifyFilter(filters, context)).toBe(expected);
    expect(toGridifyFilter(JSON.parse(JSON.stringify(filters)) as ListFilters, context)).toBe(expected);
  });

  it.each<Partial<ListFilters>>([
    {field: 'custom-deleted', fieldText: 'ab'},
    {field: 'custom-deleted', fieldOp: 'empty'},
    {field: 'custom-a1'},
    {field: 'note', fieldOp: 'empty', fieldWs: []},
  ])('ignores %j', (filters) => {
    expect(toGridifyFilter({...noFilters(), ...filters}, context)).toBeUndefined();
    expect(hasUserFilters({...noFilters(), ...filters}, context)).toBe(false);
  });

  it('ignores a text filter without a writing system', () => {
    expect(toGridifyFilter({...noFilters(), fieldText: 'ab', fieldWs: []}, context)).toBeUndefined();
  });
});

describe('morph types', () => {
  it("the view's own choice filters, but is not the user's filter", () => {
    expect(toGridifyFilter(noFilters(), lite)).toContain('MorphType=Stem');
    expect(hasUserFilters(noFilters(), lite)).toBe(false);
  });

  it('showing all is not a filter', () => {
    const filters: ListFilters = {...noFilters(), morphTypes: {base: ViewBase.FwLite, filter: 'all'}};
    expect(toGridifyFilter(filters, lite)).toBeUndefined();
    expect(hasUserFilters(filters, lite)).toBe(false);
  });

  it('a choice made in one kind of view does not follow into the other', () => {
    const filters: ListFilters = {...noFilters(), morphTypes: {base: ViewBase.FieldWorks, filter: [MorphTypeKind.Suffix]}};
    expect(morphTypesOf(filters, ViewBase.FieldWorks)).toEqual([MorphTypeKind.Suffix]);
    expect(morphTypesOf(filters, ViewBase.FwLite)).toContain(MorphTypeKind.Stem);
    expect(hasUserFilters(filters, lite)).toBe(false);
  });
});
