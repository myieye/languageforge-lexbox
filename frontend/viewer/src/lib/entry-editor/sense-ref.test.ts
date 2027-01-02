import type {IEntry, ISense} from '$lib/dotnet-types';
import type {View} from '$lib/views/view-data';
import type {WritingSystemService} from '$project/data';
import {describe, expect, it} from 'vitest';
import {linkLabel, linkLabelParts, senseInEntry, senseLabel} from './sense-ref';

describe('senseInEntry', () => {
  const a = {id: 'a'};
  const b = {id: 'b'};

  it('numbers the sense when the entry has several', () => {
    expect(senseInEntry({senses: [a, b]}, 'b')).toEqual({sense: b, number: '2'});
  });

  it('numbers a subsense below its parent', () => {
    expect(senseInEntry({senses: [a, {id: 'c', parentSenseId: 'a'}]}, 'c')).toMatchObject({number: '1.1'});
  });

  it('leaves out the number for a lone sense', () => {
    expect(senseInEntry({senses: [a]}, 'a')).toEqual({sense: a, number: undefined});
  });

  it('flags a sense the live entry no longer has', () => {
    expect(senseInEntry({senses: [a, b]}, 'gone')).toBe('deleted');
    expect(senseInEntry({}, 'gone')).toBe('deleted');
  });

  it('has nothing to say without a sense id, or for a missing or deleted entry', () => {
    expect(senseInEntry({senses: [a]}, undefined)).toBeUndefined();
    expect(senseInEntry(undefined, 'a')).toBeUndefined();
    expect(senseInEntry({deletedAt: '2026-10-02T10:00:00Z', senses: []}, 'a')).toBeUndefined();
  });
});

describe('senseLabel', () => {
  const view = {id: 'lite'} as unknown as View;
  const sense = {gloss: {}} as unknown as ISense;
  function serviceShowing(text: string): WritingSystemService {
    return {viewFirstGlossOrDef: (_: ISense, v: View) => (v === view ? text : 'wrong view')} as unknown as WritingSystemService;
  }

  it("leads with the number, then the view's gloss or definition", () => {
    expect(senseLabel(serviceShowing('house'), view, {sense, number: '2'})).toBe('2 · house');
    expect(senseLabel(serviceShowing('house'), view, {sense})).toBe('house');
  });

  it('is undefined with neither a number nor text', () => {
    expect(senseLabel(serviceShowing(''), view, {sense})).toBeUndefined();
  });

  it('keeps the number apart from a gloss that starts with a digit', () => {
    expect(senseLabel(serviceShowing('2SG'), view, {sense, number: '2'})).toBe('2 · 2SG');
    expect(senseLabel(serviceShowing(''), view, {sense, number: '2'})).toBe('2');
  });
});

describe('linkLabelParts', () => {
  const service = {
    vernacular: [{wsId: 'seh'}, {wsId: 'seh-Zxxx-x-audio', isAudio: true}],
    viewBestHeadwordWithHomograph: (entry: IEntry) => entry.lexemeForm.seh,
    viewFirstGlossOrDef: (sense: ISense) => sense.gloss.en ?? '',
    pickBestAlternative: (name: Record<string, string>) => name.en ?? '',
  } as unknown as WritingSystemService;
  const view = {senseFields: [{fieldId: 'partOfSpeechId', show: true}]} as unknown as View;

  function sense(id: string, gloss?: string, partOfSpeech?: Record<string, string>) {
    return {id, gloss: gloss ? {en: gloss} : {}, partOfSpeech: partOfSpeech && {name: partOfSpeech}};
  }
  function label(senses: ReturnType<typeof sense>[], senseId?: string, inView = view) {
    const entry = {lexemeForm: {seh: 'nyumba₂'}, senses} as unknown as IEntry;
    return linkLabel(linkLabelParts(service, inView, entry, senseId));
  }
  const noun = {en: 'Noun'};

  it('shows number, part of speech and gloss of the linked sense', () => {
    expect(label([sense('a', 'hut'), sense('b', 'house', noun)], 'b')).toBe('nyumba₂ (2 · Noun · house)');
  });

  it('leaves out the number for a lone sense', () => {
    expect(label([sense('a', 'house', noun)], 'a')).toBe('nyumba₂ (Noun · house)');
  });

  it('shows only the headword for a link to the whole entry, or to a sense that is gone', () => {
    expect(label([sense('a', 'house', noun)])).toBe('nyumba₂');
    expect(label([sense('a', 'house', noun)], 'gone')).toBe('nyumba₂');
  });

  it('leaves out what is missing or blank', () => {
    expect(label([sense('a'), sense('b', 'house')], 'b')).toBe('nyumba₂ (2 · house)');
    expect(label([sense('a'), sense('b', 'house', {})], 'b')).toBe('nyumba₂ (2 · house)');
    expect(label([sense('a'), sense('b', 'house', {en: ' '})], 'b')).toBe('nyumba₂ (2 · house)');
    expect(label([sense('a', undefined, noun)], 'a')).toBe('nyumba₂ (Noun)');
    expect(label([sense('a')], 'a')).toBe('nyumba₂');
  });

  it('names a word that is only recorded, or only has a photo', () => {
    const word = {lexemeForm: {}, citationForm: {}};
    const labelOf = (entry: object, senseId?: string) => linkLabel(linkLabelParts(service, view, entry as IEntry, senseId));
    expect(labelOf({...word, lexemeForm: {'seh-Zxxx-x-audio': 'sil-media://1'}, senses: [sense('a', 'house')]}, 'a')).toBe('Recorded word (house)');
    expect(labelOf({...word, senses: [{...sense('a'), pictures: [{}]}]})).toBe('Photo without a word');
    expect(labelOf({...word, senses: [sense('a', 'house')]}, 'a')).toBe('house');
  });

  it('leaves out the part of speech when the view hides it', () => {
    const hidden = {senseFields: [{fieldId: 'partOfSpeechId', show: false}]} as unknown as View;
    expect(label([sense('a', 'house', noun)], 'a', hidden)).toBe('nyumba₂ (house)');
    expect(label([sense('a', 'house', noun)], 'a', {senseFields: []} as unknown as View)).toBe('nyumba₂ (house)');
  });
});

describe('linkLabel', () => {
  it('shows whichever part exists', () => {
    expect(linkLabel({text: 'house', number: '2'})).toBe('2 · house');
    expect(linkLabel({})).toBeUndefined();
  });
});
