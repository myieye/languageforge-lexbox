import {describe, expect, it} from 'vitest';
import {MorphTypeKind, type IComplexFormComponent, type IEntry, type ISense, type IVariant} from '$lib/dotnet-types';
import {isAlmostSameText, joinTexts, looksLikeSameMeaning, planMerge, shouldStay, swapChoices, swapGroups} from './merge-plan';
import {MergeState} from './merge-state.svelte';
import {asString} from '$project/data/writing-system-service.svelte';

const rich = (text: string) => ({spans: [{ws: 'en', text}]});

function entry(id: string, partial: Partial<IEntry> = {}): IEntry {
  return {
    id, lexemeForm: {seh: 'nyumba'}, citationForm: {}, literalMeaning: {}, note: {}, morphType: MorphTypeKind.Stem, homographNumber: 0,
    senses: [], components: [], complexForms: [], complexFormTypes: [], variantOf: [], variants: [], publishIn: [], ...partial,
  };
}
function sense(id: string, gloss: string, partial: Partial<ISense> = {}): ISense {
  return {id, entryId: '', gloss: gloss ? {en: gloss} : {}, definition: {}, semanticDomains: [], exampleSentences: [], pictures: [], ...partial};
}
const component = (complexFormEntryId: string, componentEntryId: string, componentSenseId?: string): IComplexFormComponent =>
  ({id: `${complexFormEntryId}-${componentEntryId}`, complexFormEntryId, componentEntryId, componentSenseId});
const variant = (variantEntryId: string, mainEntryId: string, mainSenseId?: string): IVariant =>
  ({id: `${variantEntryId}-${mainEntryId}`, variantEntryId, mainEntryId, mainSenseId, types: [], hideMinorEntry: false, comment: {}});

describe('planMerge', () => {
  it('moves every meaning after the existing ones and leaves its input alone', () => {
    const target = entry('a', {senses: [sense('a1', 'house')]});
    const source = entry('b', {senses: [sense('b1', 'hut'), sense('b2', 'home')]});
    const before = JSON.stringify([target, source]);
    const plan = planMerge(target, source);
    expect(plan.target.senses.map(s => [s.id, s.entryId])).toEqual([['a1', 'a'], ['b1', 'a'], ['b2', 'a']]);
    expect(plan.source).toBeUndefined();
    expect(plan.conflicts).toEqual([]);
    expect(JSON.stringify([target, source])).toBe(before);
  });

  it('fills gaps without asking, and asks when the headwords differ', () => {
    const plan = planMerge(entry('a'), entry('b', {lexemeForm: {seh: 'Nyumba', ny: 'nyumba'}}));
    expect(plan.target.lexemeForm).toEqual({seh: 'nyumba', ny: 'nyumba'});
    expect(plan.dropped).toMatchObject([{key: 'entry|lexemeForm|seh', target: 'nyumba', source: 'Nyumba', both: undefined, keep: 'target'}]);
    const chosen = planMerge(entry('a'), entry('b', {lexemeForm: {seh: 'Nyumba'}}), {choices: {'entry|lexemeForm|seh': 'source'}});
    expect(chosen.target.lexemeForm).toEqual({seh: 'Nyumba'});
  });

  it('never changes the headword by filling in a citation form', () => {
    const source = entry('b', {citationForm: {seh: 'nyumba zikulu'}});
    const plan = planMerge(entry('a'), source);
    expect(plan.target.citationForm).toEqual({});
    expect(plan.dropped).toMatchObject([{key: 'entry|citationForm|seh', target: '', source: 'nyumba zikulu'}]);
    expect(planMerge(entry('a'), source, {choices: {'entry|citationForm|seh': 'source'}}).target.citationForm).toEqual({seh: 'nyumba zikulu'});
  });

  it('takes a citation form that shows the same word', () => {
    const plan = planMerge(entry('a'), entry('b', {citationForm: {seh: 'nyumba'}}));
    expect(plan.target.citationForm).toEqual({seh: 'nyumba'});
    expect(plan.conflicts).toEqual([]);
  });

  it('joins notes unless told otherwise, and says what is lost', () => {
    const [target, source] = [entry('a', {note: {en: rich('check')}}), entry('b', {note: {en: rich('ask again')}})];
    const plan = planMerge(target, source);
    expect(asString(plan.target.note.en)).toBe('check; ask again');
    expect(plan.dropped).toEqual([]);
    const kept = planMerge(target, source, {choices: {'entry|note|en': 'target'}});
    expect(asString(kept.target.note.en)).toBe('check');
    expect(kept.dropped).toHaveLength(1);
  });

  it('can not join recordings', () => {
    const plan = planMerge(entry('a', {citationForm: {'seh-Zxxx-x-audio': 'a.wav'}}), entry('b', {citationForm: {'seh-Zxxx-x-audio': 'b.wav'}}));
    expect(plan.conflicts).toMatchObject([{both: undefined, keep: 'target'}]);
  });

  it('refuses a stem and an affix', () => {
    expect(planMerge(entry('a'), entry('b', {morphType: MorphTypeKind.Suffix})).problem).toBe('morphType');
    expect(planMerge(entry('a'), entry('b', {morphType: MorphTypeKind.Root})).problem).toBeUndefined();
  });

  it('points links to the word that stays, once, and drops the ones between the two', () => {
    const target = entry('a', {complexForms: [component('x', 'a'), component('b', 'a')], variants: [variant('v', 'a')]});
    const source = entry('b', {components: [component('b', 'a'), component('b', 'c')], complexForms: [component('x', 'b'), component('y', 'b')], variants: [variant('v', 'b'), variant('w', 'b')]});
    const plan = planMerge(target, source);
    expect(plan.target.complexForms.map(c => [c.complexFormEntryId, c.componentEntryId])).toEqual([['x', 'a'], ['y', 'a']]);
    expect(plan.target.components.map(c => [c.complexFormEntryId, c.componentEntryId])).toEqual([['a', 'c']]);
    expect(plan.target.variants.map(v => [v.variantEntryId, v.mainEntryId])).toEqual([['v', 'a'], ['w', 'a']]);
    expect(plan.linksBetween).toBe(1);
    expect(plan.added).toMatchObject({complexForms: 1, components: 1, variants: 1});
    expect(plan.problem).toBeUndefined();
  });

  it('refuses a merge that makes a circle through another word', () => {
    const target = entry('a', {components: [component('a', 'c')]});
    const source = entry('b', {complexForms: [component('c', 'b')]});
    expect(planMerge(target, source).problem).toBe('loop');
  });
});

describe('combining meanings', () => {
  const noun = {partOfSpeechId: 'noun'};
  const target = entry('a', {senses: [sense('a1', 'house', {...noun, exampleSentences: [{id: 'e1', senseId: 'a1', sentence: {}, translations: []}]})], variants: [variant('v', 'a', 'a1')]});
  const source = entry('b', {
    senses: [sense('b1', 'home', {partOfSpeechId: 'verb', exampleSentences: [{id: 'e2', senseId: 'b1', sentence: {}, translations: []}], pictures: [{id: 'p', mediaUri: 'x', caption: {}}]}), sense('b2', 'hut')],
    variants: [variant('v', 'b', 'b1'), variant('w', 'b', 'b1')],
  });

  it('keeps both glosses, all examples and pictures, and asks about the part of speech', () => {
    const plan = planMerge(target, source, {groups: [['a1', 'b1']]});
    expect(plan.target.senses.map(s => s.id)).toEqual(['a1', 'b2']);
    const [combined] = plan.target.senses;
    expect(combined.gloss).toEqual({en: 'house; home'});
    expect(combined.exampleSentences.map(e => [e.id, e.senseId])).toEqual([['e1', 'a1'], ['e2', 'a1']]);
    expect(combined.pictures.map(p => p.id)).toEqual(['p']);
    expect(plan.dropped).toMatchObject([{field: 'partOfSpeechId', target: 'noun', source: 'verb'}]);
    expect(plan.target.variants.map(v => [v.variantEntryId, v.mainSenseId])).toEqual([['v', 'a1'], ['w', 'a1']]);
  });

  it('keeps the first meaning of a group, also one of the source', () => {
    const plan = planMerge(target, source, {groups: [['b1', 'a1']]});
    expect(plan.target.senses.map(s => [s.id, s.entryId])).toEqual([['b1', 'a'], ['b2', 'a']]);
    expect(plan.target.senses[0].gloss).toEqual({en: 'home; house'});
  });

  it('combines three', () => {
    const plan = planMerge(target, source, {groups: [['a1', 'b1', 'b2']]});
    expect(plan.target.senses.map(s => s.gloss)).toEqual([{en: 'house; home; hut'}]);
  });

  it('ignores groups with meanings that are gone', () => {
    expect(planMerge(target, source, {groups: [['a1', 'deleted']]}).target.senses).toHaveLength(3);
  });
});

describe('moving only some meanings', () => {
  it('leaves both words and their own fields', () => {
    const target = entry('a', {senses: [sense('a1', 'house')]});
    const source = entry('b', {lexemeForm: {seh: 'other'}, note: {en: rich('note')}, senses: [sense('b1', 'home'), sense('b2', 'hut')]});
    const plan = planMerge(target, source, {staying: ['b2']});
    expect(plan.target.senses.map(s => s.id)).toEqual(['a1', 'b1']);
    expect(plan.source?.senses.map(s => s.id)).toEqual(['b2']);
    expect(plan.target.note).toEqual({});
    expect(plan.conflicts).toEqual([]);
  });
});

describe('nothing is lost without a word about it', () => {
  // Every text of both words is in the result or in `dropped`, whatever is chosen
  const texts = (e: IEntry) => [
    ...Object.values(e.lexemeForm), ...Object.values(e.citationForm), ...Object.values(e.note).map(asString),
    ...e.senses.flatMap(s => [...Object.values(s.gloss), ...Object.values(s.definition).map(asString), ...s.exampleSentences.map(x => x.id), ...s.semanticDomains.map(d => d.code)]),
  ].flatMap(text => (text ?? '').split('; ')).filter(text => text);
  let seed = 1;
  const random = (n: number) => { seed = (seed * 48271) % 2147483647; return seed % n; };
  const word = () => ['house', 'House', 'home', 'hut; home', 'casa', '', ''][random(7)];
  function randomEntry(id: string): IEntry {
    return entry(id, {
      lexemeForm: {seh: ['nyumba', 'Nyumba', 'nyumbà', ''][random(4)], ny: word()}, citationForm: {seh: word()}, note: {en: rich(word()), pt: rich(word())},
      senses: Array.from({length: random(4)}, (_, i) => sense(`${id}${i}`, word(), {
        definition: {en: rich(word())}, partOfSpeechId: [undefined, 'noun', 'verb'][random(3)],
        exampleSentences: random(2) ? [{id: `ex-${id}${i}`, senseId: `${id}${i}`, sentence: {}, translations: []}] : [],
        semanticDomains: random(2) ? [{id: `d${random(3)}`, code: `${random(3)}`, name: {}, abbreviation: {}, description: {}, predefined: true}] : [],
      })),
    });
  }
  it('holds for 2000 random merges', () => {
    let withDropped = 0;
    for (let run = 0; run < 2000; run++) {
      const [a, b] = [randomEntry('a'), randomEntry('b')];
      const ids = [...a.senses, ...b.senses].map(s => s.id).sort(() => random(3) - 1);
      const groups = [ids.splice(0, random(4)), ids.splice(0, random(3))];
      const first = planMerge(a, b, {groups});
      const choices = Object.fromEntries(first.conflicts.map(c => [c.key, (['target', 'source', 'both'] as const)[random(3)]]));
      const plan = planMerge(a, b, {groups, choices});
      // Joining keeps one of two parts that differ only in case; the screen shows the joined text
      const after = new Set([...texts(plan.target), ...plan.dropped.flatMap(d => `${d.target}; ${d.source}`.split('; '))].map(t => t.toLowerCase()));
      for (const text of [...texts(a), ...texts(b)].map(t => t.trim().toLowerCase())) {
        // Domains with the same id count as the same one
        if (/^\d$/.test(text)) continue;
        expect(after, JSON.stringify({text, a, b, groups, choices})).toContain(text);
      }
      if (plan.dropped.length) withDropped++;
    }
    expect(withDropped).toBeGreaterThan(200);
  });
});

describe('which word stays', () => {
  it('does not depend on where the user started', () => {
    const [a, b] = [entry('a', {homographNumber: 2}), entry('b', {homographNumber: 1})];
    expect(shouldStay(a, b)).toBe(false);
    expect(shouldStay(b, a)).toBe(true);
    const more = entry('c', {senses: [sense('c1', 'x')]});
    expect([shouldStay(a, more), shouldStay(more, a)]).toEqual([false, true]);
    expect([shouldStay(entry('x'), entry('y')), shouldStay(entry('y'), entry('x'))]).toEqual([true, false]);
  });
});

describe('texts', () => {
  it('compares and joins', () => {
    expect(isAlmostSameText('Cafe', 'café ')).toBe(true);
    expect(joinTexts('house; home', 'home; hut')).toBe('house; home; hut');
    expect(joinTexts('child', 'Child; young one')).toBe('child; young one');
    expect(looksLikeSameMeaning(sense('1', 'house; home'), sense('2', 'Home'))).toBe(true);
    expect(looksLikeSameMeaning(sense('1', 'house', {partOfSpeechId: 'n'}), sense('2', 'house', {partOfSpeechId: 'v'}))).toBe(false);
    expect(looksLikeSameMeaning(sense('1', ''), sense('2', ''))).toBe(false);
  });
});

describe('MergeState', () => {
  const [a, b] = [entry('a', {senses: [sense('a1', 'house'), sense('a2', 'hut')], note: {en: rich('one')}}), entry('b', {senses: [sense('b1', 'House')], note: {en: rich('two')}})];

  it('suggests meanings that look the same, but does not combine them', () => {
    const state = new MergeState(b, a);
    expect(state.target.id).toBe('a');
    expect(state.alike).toEqual([['a1', 'b1']]);
    expect(state.plan.target.senses).toHaveLength(3);
    state.combine('b1', 'a1');
    expect(state.alike).toEqual([]);
    expect(state.plan.target.senses.map(s => s.id)).toEqual(['a1', 'a2']);
    state.separate('b1');
    expect(state.plan.target.senses).toHaveLength(3);
    expect(state.hasChanges).toBe(false);
  });

  it('keeps the choices when the words swap', () => {
    const state = new MergeState(a, b);
    state.combine('b1', 'a1');
    state.choose('entry|note|en', 'source');
    state.swap();
    expect(state.target.id).toBe('b');
    expect(state.plan.target.senses.map(s => s.id)).toEqual(['b1', 'a2']);
    expect(asString(state.plan.target.note.en)).toBe('two');
  });

  it('starts with nothing moved for the two columns, and merges once the source is empty', () => {
    const state = new MergeState(a, b, true);
    expect(state.plan.source?.senses.map(s => s.id)).toEqual(['b1']);
    state.move('b1', 'target');
    expect(state.plan.source).toBeUndefined();
    state.move('b1', 'source');
    expect(state.plan.source).toBeDefined();
    state.combine('b1', 'a1');
    expect(state.plan.source).toBeUndefined();
  });

  it('survives a change from elsewhere', () => {
    const state = new MergeState(a, b);
    state.combine('b1', 'a1');
    state.refresh({...b, senses: []});
    expect(state.plan.target.senses.map(s => s.id)).toEqual(['a1', 'a2']);
  });
});

describe('swapping', () => {
  it('turns groups and choices round', () => {
    expect(swapGroups([['a1', 'b1', 'b2']], entry('b', {senses: [sense('b1', ''), sense('b2', '')]}))).toEqual([['b1', 'b2', 'a1']]);
    expect(swapChoices({'entry|note|en': 'both', 'entry|lexemeForm|seh': 'target', 'sense:b1|gloss|en': 'target'})).toEqual({'entry|note|en': 'both', 'entry|lexemeForm|seh': 'source'});
  });
});
