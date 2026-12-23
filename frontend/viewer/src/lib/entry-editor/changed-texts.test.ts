import {describe, expect, it} from 'vitest';

import type {IEntry} from '$lib/dotnet-types';
import {changedTexts, missingTexts, textsTypedInRemovedParts} from './changed-texts';

function rich(...texts: string[]) {
  return {spans: texts.map((text) => ({text, ws: 'en'}))};
}

function example(id: string, sentence: string) {
  return {id, senseId: 's', sentence: {en: rich(sentence)}, translations: []};
}

function entry(...senses: {id: string; gloss: string; examples?: ReturnType<typeof example>[]}[]): IEntry {
  return {
    id: 'entry',
    lexemeForm: {en: 'word'},
    senses: senses.map(({id, gloss, examples = []}) => ({id, entryId: 'entry', gloss: {en: gloss}, exampleSentences: examples})),
  } as unknown as IEntry;
}

describe('changedTexts', () => {
  it('finds new and changed texts, without ids or list items', () => {
    const before = {...entry({id: 'a', gloss: 'one'}, {id: 'b', gloss: 'two'}), note: {en: rich('old')}};
    const after = {
      ...entry({id: 'b', gloss: 'two!'}, {id: 'a', gloss: 'one'}, {id: 'c', gloss: 'three', examples: [example('x', 'four')]}),
      note: {en: rich('new ', 'note')},
      publishIn: [{id: 'p', name: {en: 'Main'}}],
    };
    expect(changedTexts(before, after).sort()).toEqual(['four', 'new note', 'three', 'two!']);
  });

  it('finds nothing when text was only cleared', () => {
    expect(changedTexts(entry({id: 'a', gloss: 'one'}), entry({id: 'a', gloss: ''}))).toEqual([]);
  });
});

describe('missingTexts', () => {
  it('ignores how accents are encoded', () => {
    expect(missingTexts(entry({id: 'a', gloss: 'e\u0301te\u0301'}), ['\u00e9t\u00e9', 'other'])).toEqual(['other']);
  });
});

describe('textsTypedInRemovedParts', () => {
  const saved = entry({id: 'a', gloss: 'one', examples: [example('x', 'ex')]}, {id: 'b', gloss: 'two'});

  it('finds text typed in a removed sense or example only', () => {
    const edited = entry({id: 'a', gloss: 'one typed', examples: [example('x', 'ex typed')]}, {id: 'b', gloss: 'two typed'});
    expect(textsTypedInRemovedParts(saved, edited, entry({id: 'a', gloss: 'one'}))).toEqual(['ex typed', 'two typed']);
    expect(textsTypedInRemovedParts(saved, edited, entry({id: 'b', gloss: 'two'}))).toEqual(['one typed', 'ex typed']);
  });

  it('finds nothing in removed parts nobody was typing in', () => {
    expect(textsTypedInRemovedParts(saved, saved, entry())).toEqual([]);
  });
});
