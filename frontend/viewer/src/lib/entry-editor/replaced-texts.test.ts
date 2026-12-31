import {describe, expect, it} from 'vitest';

import type {IEntry} from '$lib/dotnet-types';
import {replacedTexts} from './replaced-texts';
import cases from './same-text.fixture.json';

const rich = (text: string, ws = 'en') => ({spans: [{text, ws}]});
const entry = (value: object) => ({id: 'entry', ...value}) as unknown as IEntry;
const texts = (before: object, after: object, replaced: object) => replacedTexts(entry(before), entry(after), entry(replaced));

describe('replacedTexts', () => {
  // The backend tells only of a save that it would refuse. These are refused, but not for a text.
  const NO_TEXT = ['morph type', 'part of speech', 'own removes a meaning that got an example']; // an empty one

  it.each(cases)('has a text where the backend refuses to replace one: $name', ({name, before, after, current, refused}) => {
    const replaced = replacedTexts(before as unknown as IEntry, after as unknown as IEntry, current as unknown as IEntry);
    expect(replaced.length > 0).toBe(refused && !NO_TEXT.includes(name));
  });

  it('says where each text was, in every writing system', () => {
    const [before, after, theirs] = [['a', 'b'], ['mine', 'b'], ['theirs', 'c']].map(([en, fr], i) => ({
      senses: [{
        id: 'sense', gloss: {en, fr}, customFields: {texts: {field: {fr: rich(['x', 'my x', 'their x'][i], 'fr')}}},
        exampleSentences: [{id: 'example', customFields: {texts: {other: {en: rich(en)}}}, reference: rich(en), translations: [{id: 'translation', text: {en: rich(en)}}]}],
      }],
    }));
    expect(texts(before, after, theirs)).toEqual(expect.arrayContaining([
      {subjectId: 'sense', fieldId: 'gloss', wsId: 'en', own: 'mine', text: 'theirs'},
      {subjectId: 'sense', fieldId: 'custom-field', wsId: 'fr', own: 'my x', text: 'their x'},
      {subjectId: 'example', fieldId: 'custom-other', wsId: 'en', own: 'mine', text: 'theirs'},
      {subjectId: 'example', fieldId: 'reference', wsId: '', own: 'mine', text: 'theirs'},
      {subjectId: 'example', fieldId: 'translations', wsId: 'en', own: 'mine', text: 'theirs'},
    ]));
    expect(texts(before, after, theirs)).toHaveLength(5);
  });

  it('has the only text of a custom field, also from another language', () => {
    const [before, after, theirs] = [undefined, {en: rich('mine')}, {fr: rich('theirs', 'fr')}]
      .map((field) => entry({senses: [{id: 'sense', customFields: {texts: field ? {field} : {}}}]}));
    expect(replacedTexts(before, after, theirs, (id) => id === 'custom-field'))
      .toEqual([{subjectId: 'sense', fieldId: 'custom-field', wsId: '', own: 'mine', text: 'theirs'}]);
    expect(replacedTexts(before, after, theirs)).toEqual([]);
  });

  it('has what was changed or added in a meaning that the edit deletes, and nothing else', () => {
    const before = {senses: [{id: 'sense', gloss: {en: 'a', fr: 'b'}}]};
    const theirs = {senses: [{id: 'sense', gloss: {en: 'theirs', fr: 'b'}, exampleSentences: [{id: 'example', sentence: {fr: rich('new', 'fr')}}]}]};
    expect(texts(before, {senses: []}, theirs).map(({text}) => text)).toEqual(['theirs', 'new']);
  });

  it('has nothing for a text whose meaning somebody deleted', () => {
    const [before, after] = ['a', 'mine'].map((en) => ({senses: [{id: 'sense', gloss: {en}}]}));
    expect(texts(before, after, {senses: []})).toEqual([]);
  });

  it('finds an example that moved to another meaning', () => {
    const [before, after] = ['a', 'mine'].map((text) => ({senses: [{id: 's1', exampleSentences: [{id: 'example', sentence: {en: rich(text)}}]}]}));
    const theirs = {senses: [{id: 's2', exampleSentences: [{id: 'example', sentence: {en: rich('theirs')}}]}]};
    expect(texts(before, after, theirs)).toEqual([{subjectId: 'example', fieldId: 'sentence', wsId: 'en', own: 'mine', text: 'theirs'}]);
  });
});
