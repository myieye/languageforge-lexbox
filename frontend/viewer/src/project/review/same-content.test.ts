import {describe, expect, it} from 'vitest';
import type {IEntry} from '$lib/dotnet-types';
import {sameContent} from './same-content';

const word = (changes: object = {}) => ({
  id: 'w', lexemeForm: {seh: 'nyumba'}, citationForm: {}, note: {}, homographNumber: 0, publishIn: [{id: 'p', name: {en: 'Main'}}],
  senses: [{id: 's', order: 1, gloss: {en: 'house'}, partOfSpeechId: 'n', partOfSpeech: {id: 'n', name: {en: 'noun'}}, semanticDomains: []}],
  ...changes,
}) as unknown as IEntry;

describe('sameContent', () => {
  it.each<[string, object]>([
    ['an empty text that is left out', {citationForm: {seh: ''}, note: undefined}],
    ['a homograph number', {homographNumber: 2}],
    ['a renamed publication', {publishIn: [{id: 'p', name: {en: 'Big one'}}]}],
    ['a word that now has this one as a part', {complexForms: [{id: 'c'}]}],
    ['a new variant of it, which only changes the variant', {variants: [{id: 'v', variantEntryId: 'other', mainEntryId: 'w'}]}],
    // eslint-disable-next-line @typescript-eslint/naming-convention
    ['a type name that only one of the calls gives', {$type: 'Entry'}],
    ['order numbers, empty lists and a renamed part of speech', {
      senses: [{id: 's', order: 7, gloss: {en: 'house'}, partOfSpeechId: 'n', partOfSpeech: {id: 'n', name: {en: 'Noun'}}, exampleSentences: []}],
    }],
  ])('is the same after %s', (_, changes) => expect(sameContent(word(), word(changes))).toBe(true));

  it('is the same however an accent is stored', () => {
    expect(sameContent(word({lexemeForm: {seh: '\u00e9'}}), word({lexemeForm: {seh: 'e\u0301'}}))).toBe(true);
  });

  it.each<[string, object]>([
    ['another text', {lexemeForm: {seh: 'nyumbani'}}],
    ['another writing system', {lexemeForm: {por: 'nyumba'}}],
    ['another publication', {publishIn: [{id: 'q'}]}],
    ['a removed sense', {senses: []}],
    ['another part of speech', {senses: [{id: 's', gloss: {en: 'house'}, partOfSpeechId: 'v'}]}],
  ])('is not the same after %s', (_, changes) => expect(sameContent(word(), word(changes))).toBe(false));

  it('a variant is the same when its main word or a type of it has another name, but not when the link says something else', () => {
    const variant = (changes: object = {}) => word({variantOf: [{variantEntryId: 'w', variantHeadword: 'nyumba', mainEntryId: 'm', mainHeadword: 'main',
      types: [{id: 't', name: {en: 'Spelling'}}], hideMinorEntry: false, comment: {}, ...changes}]});
    expect(sameContent(variant(), variant({variantHeadword: 'x', mainHeadword: 'y', types: [{id: 't', name: {en: 'Other'}}]}))).toBe(true);
    for (const change of [{mainEntryId: 'n'}, {mainSenseId: 's'}, {types: []}, {types: [{id: 'u'}]}, {hideMinorEntry: true}, {comment: {en: {spans: [{text: 'x'}]}}}]) {
      expect(sameContent(variant(), variant(change))).toBe(false);
    }
  });

  it('a text in a custom field is content', () => {
    const text = (value: string) => word({customFields: {texts: {field: {en: {spans: [{text: value, ws: 'en'}]}}}}});
    expect(sameContent(text('a'), text('a'))).toBe(true);
    expect(sameContent(text('a'), text('b'))).toBe(false);
  });

  it('is not the same when the senses change places', () => {
    const [a, b] = [{id: 'a', gloss: {en: '1'}}, {id: 'b', gloss: {en: '2'}}];
    expect(sameContent(word({senses: [a, b]}), word({senses: [b, a]}))).toBe(false);
  });
});
