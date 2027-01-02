import {describe, expect, it} from 'vitest';
import {MorphTypeKind, type ICustomFieldDefinition, type IComplexFormComponent, type IEntry, type ISense, type IVariant} from '$lib/dotnet-types';
import type {IRichSpan} from '$lib/dotnet-types/generated-types/MiniLcm/Models/IRichSpan';
import {RichTextToggle} from '$lib/dotnet-types/generated-types/MiniLcm/Models/RichTextToggle';
import {isAlmostSameText, joinTexts, looksLikeSameMeaning, mergeRequest, planMerge, shouldStay, swapChoices, swapGroups, type MergeChoices} from './merge-plan';
import {areLinkedThroughOthers} from './merge-links';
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

type TextsOf<T> = Exclude<{[K in keyof T]-?: string extends keyof T[K] ? K : never}[keyof T], undefined>;

describe('planMerge', () => {
  // A new text doesn't compile until it is here, and is lost in a merge until planMerge has it. The backend has such tests in TextsInMergesTests
  const entryTexts: Record<TextsOf<IEntry>, true> = {lexemeForm: true, citationForm: true, literalMeaning: true, note: true};
  const senseTexts: Record<TextsOf<ISense>, true> = {gloss: true, definition: true};

  it.each(Object.keys(entryTexts) as TextsOf<IEntry>[])('keeps the %s that only the merged word has', text => {
    const target = entry('a', {lexemeForm: {}});
    expect(planMerge(target, entry('b', {lexemeForm: {}, [text]: {en: 'text'}})).result[text]).toEqual({en: 'text'});
  });

  it.each(Object.keys(senseTexts) as TextsOf<ISense>[])('keeps the %s that only the combined meaning has', text => {
    const [target, source] = [entry('a', {senses: [sense('a1', '')]}), entry('b', {senses: [sense('b1', '', {[text]: {en: 'text'}})]})];
    expect(planMerge(target, source, {groups: [['a1', 'b1']]}).result.senses[0][text]).toEqual({en: 'text'});
  });

  it('moves every meaning after the existing ones and leaves its input alone', () => {
    const target = entry('a', {senses: [sense('a1', 'house')]});
    const source = entry('b', {senses: [sense('b1', 'hut'), sense('b2', 'home')]});
    const before = JSON.stringify([target, source]);
    const plan = planMerge(target, source);
    expect(plan.result.senses.map(s => [s.id, s.entryId])).toEqual([['a1', 'a'], ['b1', 'a'], ['b2', 'a']]);
    expect(plan.conflicts).toEqual([]);
    expect(JSON.stringify([target, source])).toBe(before);
  });

  it('fills gaps without asking, and asks when the headwords differ', () => {
    const plan = planMerge(entry('a'), entry('b', {lexemeForm: {seh: 'Nyumba', ny: 'nyumba'}}));
    expect(plan.result.lexemeForm).toEqual({seh: 'nyumba', ny: 'nyumba'});
    expect(plan.dropped).toMatchObject([{key: 'entry|lexemeForm|seh', target: 'nyumba', source: 'Nyumba', both: undefined, keep: 'target'}]);
    const chosen = planMerge(entry('a'), entry('b', {lexemeForm: {seh: 'Nyumba'}}), {choices: {'entry|lexemeForm|seh': 'source'}});
    expect(chosen.result.lexemeForm).toEqual({seh: 'Nyumba'});
  });

  it('knows which lexeme form FieldWorks keeps as an allomorph', () => {
    const target = entry('a', {lexemeForm: {seh: 'nyumba', ny: 'nyumba'}, citationForm: {seh: 'nyumba'}});
    const source = entry('b', {lexemeForm: {seh: 'khumbi', ny: 'khumbi'}, citationForm: {seh: 'khumbi'}});
    const keysOf = (headwordWsId: string | undefined, choices: MergeChoices = {}) => {
      const {keptAsAllomorph, dropped} = planMerge(target, source, {choices, headwordWsId});
      return [keptAsAllomorph, dropped].map(conflicts => conflicts.map(({key}) => key.replace('entry|', '')));
    };
    expect(keysOf(undefined)).toEqual([[], ['lexemeForm|seh', 'lexemeForm|ny', 'citationForm|seh']]);
    expect(keysOf('seh')).toEqual([['lexemeForm|seh', 'lexemeForm|ny'], ['citationForm|seh']]);
    const both: MergeChoices = {'entry|lexemeForm|seh': 'source', 'entry|lexemeForm|ny': 'source'};
    expect(keysOf('seh', both)).toEqual([['lexemeForm|seh', 'lexemeForm|ny'], ['citationForm|seh']]);
    // What is chosen from the other form is written over a text of the headword
    expect(keysOf('seh', {'entry|lexemeForm|ny': 'source'})).toEqual([['lexemeForm|seh'], ['lexemeForm|ny', 'citationForm|seh']]);
    const recorded = (id: string, form: string) => entry(id, {lexemeForm: {'seh': form, 'seh-Zxxx-x-audio': `sil-media://${form}`}});
    const {keptAsAllomorph, dropped} = planMerge(recorded('a', 'nyumba'), recorded('b', 'khumbi'), {headwordWsId: 'seh'});
    expect([keptAsAllomorph, dropped].map(conflicts => conflicts.map(({wsId}) => wsId))).toEqual([['seh'], ['seh-Zxxx-x-audio']]);
    // The same headword, so there is only one form afterwards
    const same = planMerge(target, entry('b', {lexemeForm: {seh: 'nyumba', ny: 'khumbi'}}), {headwordWsId: 'seh'});
    expect([same.keptAsAllomorph.length, same.dropped.length]).toEqual([0, 1]);
  });

  it('never changes the headword by filling in a citation form', () => {
    const source = entry('b', {citationForm: {seh: 'nyumba zikulu'}});
    const plan = planMerge(entry('a'), source);
    expect(plan.result.citationForm).toEqual({});
    expect(plan.dropped).toMatchObject([{key: 'entry|citationForm|seh', target: '', source: 'nyumba zikulu'}]);
    expect(planMerge(entry('a'), source, {choices: {'entry|citationForm|seh': 'source'}}).result.citationForm).toEqual({seh: 'nyumba zikulu'});
  });

  it('takes a citation form that shows the same word', () => {
    const plan = planMerge(entry('a'), entry('b', {citationForm: {seh: 'nyumba'}}));
    expect(plan.result.citationForm).toEqual({seh: 'nyumba'});
    expect(plan.conflicts).toEqual([]);
  });

  it('joins notes unless told otherwise, and says what is lost', () => {
    const [target, source] = [entry('a', {note: {en: rich('check')}}), entry('b', {note: {en: rich('ask again')}})];
    const plan = planMerge(target, source);
    expect(asString(plan.result.note.en)).toBe('check; ask again');
    expect(plan.dropped).toEqual([]);
    const kept = planMerge(target, source, {choices: {'entry|note|en': 'target'}});
    expect(asString(kept.result.note.en)).toBe('check');
    expect(kept.dropped).toHaveLength(1);
  });

  it('knows writing systems that the view hides or the project no longer has', () => {
    const plan = planMerge(entry('a', {note: {xx: rich('one')}}), entry('b', {citationForm: {'qaa-x-old': 'x'}, note: {xx: rich('two'), yy: rich('three')}}));
    expect(plan.result.citationForm).toEqual({'qaa-x-old': 'x'});
    expect(asString(plan.result.note.xx)).toBe('one; two');
    expect(asString(plan.result.note.yy)).toBe('three');
    expect(plan.conflicts.map(c => c.wsId)).toEqual(['xx']);
  });

  it('can not join recordings', () => {
    const plan = planMerge(entry('a', {citationForm: {'seh-Zxxx-x-audio': 'a.wav'}}), entry('b', {citationForm: {'seh-Zxxx-x-audio': 'b.wav'}}));
    expect(plan.conflicts).toMatchObject([{both: undefined, keep: 'target'}]);
    const recording = (id: string) => entry(id, {note: {'en-Zxxx-x-audio': rich(`${id}.wav`)}, senses: [sense(`${id}1`, '', {gloss: {'en-Zxxx-x-audio': `${id}.wav`}})]});
    const {conflicts, dropped} = planMerge(recording('a'), recording('b'), {groups: [['a1', 'b1']], choices: {'entry|note|en-Zxxx-x-audio': 'both'}});
    expect(conflicts).toMatchObject([{field: 'note', both: undefined, keep: 'target'}, {field: 'gloss', both: undefined, keep: 'target'}]);
    expect(dropped.map(({source}) => source)).toEqual(['b.wav', 'b.wav']);
  });

  it('asks which morph type to keep, and prefers a known one', () => {
    const root = entry('b', {morphType: MorphTypeKind.Root});
    expect(planMerge(entry('a'), root).dropped).toMatchObject([{field: 'morphType', source: MorphTypeKind.Root}]);
    expect(planMerge(entry('a'), root, {choices: {'entry|morphType': 'source'}}).result.morphType).toBe(MorphTypeKind.Root);
    expect(planMerge(entry('a', {morphType: MorphTypeKind.Unknown}), root)).toMatchObject({result: {morphType: MorphTypeKind.Root}, conflicts: []});
  });

  it('offers no joined text when only the case differs, and lists the one that goes', () => {
    const plan = planMerge(entry('a', {note: {en: rich('check')}}), entry('b', {note: {en: rich('Check')}}));
    expect(plan.dropped).toMatchObject([{target: 'check', source: 'Check', both: undefined}]);
  });

  it('refuses a stem and an affix', () => {
    expect(planMerge(entry('a'), entry('b', {morphType: MorphTypeKind.Suffix})).problem).toBe('morphType');
    expect(planMerge(entry('a'), entry('b', {morphType: MorphTypeKind.Root})).problem).toBeUndefined();
  });

  it('points links to the word that stays, once, and drops the ones between the two', () => {
    const target = entry('a', {complexForms: [component('x', 'a'), component('b', 'a')], variants: [variant('v', 'a')]});
    const source = entry('b', {components: [component('b', 'a'), component('b', 'c')], complexForms: [component('x', 'b'), component('y', 'b')], variants: [variant('v', 'b'), variant('w', 'b')]});
    const plan = planMerge(target, source);
    expect(plan.result.complexForms.map(c => [c.complexFormEntryId, c.componentEntryId])).toEqual([['x', 'a'], ['y', 'a']]);
    expect(plan.result.components.map(c => [c.complexFormEntryId, c.componentEntryId])).toEqual([['a', 'c']]);
    expect(plan.result.variants.map(v => [v.variantEntryId, v.mainEntryId])).toEqual([['v', 'a'], ['w', 'a']]);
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

const customFields = [['one', 'String'], ['many', 'MultiUnicode']].map(([id, type]) => ({id, type}) as ICustomFieldDefinition);
const textIn = (ws: string, text: string) => ({[ws]: {spans: [{ws, text}]}});

describe('custom fields', () => {
  it('names those that only FieldWorks has the values of, and what happens to them', () => {
    const field = (label: string, type: string, valuesAreSynced = false, className = 'LexEntry') => ({id: label, label, type, valuesAreSynced, class: className}) as ICustomFieldDefinition;
    const fields = [
      field('text', 'MultiString', true), field('not read', 'MultiString'), field('list', 'RC'), field('paragraphs', 'OA'), field('date', 'GenDate'), field('item', 'RA'),
      field('number', 'Integer', false, 'LexSense'), field('of an example', 'Integer', false, 'LexExampleSentence'),
    ];
    const [a, b] = [entry('a', {senses: [sense('a1', 'a')]}), entry('b', {senses: [sense('b1', 'b')]})];
    const labels = (options: Parameters<typeof planMerge>[2]) => {
      const {joined, single} = planMerge(a, b, {customFields: fields, ...options}).notShown;
      return {joined: joined.map(f => f.label), single: single.map(f => f.label)};
    };
    expect(labels({})).toEqual({joined: ['not read', 'list', 'paragraphs'], single: ['date', 'item']});
    // Only then two meanings can each have one
    expect(labels({groups: [['a1', 'b1']]}).single).toEqual(['date', 'item', 'number']);
  });

  const audio = 'en-Zxxx-x-audio';
  const custom = (id: string, texts: NonNullable<IEntry['customFields']>['texts']) => entry(id, {customFields: {texts}});
  const plan = (a: IEntry, b: IEntry, choices?: MergeChoices) => planMerge(a, b, {customFields, choices});
  const show = (of: Pick<IEntry, 'customFields'>, id: string) => Object.entries(of.customFields?.texts[id] ?? {}).map(([ws, text]) => `${ws}: ${asString(text)}`);

  it('are joined, and nothing is lost', () => {
    const both = plan(custom('a', {one: textIn('en', 'old'), many: textIn('en', 'x')}), custom('b', {one: textIn('en', 'new'), many: {...textIn('en', 'y'), ...textIn('pt', 'z')}}));
    expect(show(both.result, 'one')).toEqual(['en: old; new']);
    expect(show(both.result, 'many')).toEqual(['en: x; y', 'pt: z']);
    expect(both.conflicts.map(c => [c.customFieldId, c.wsId, c.keep])).toEqual([['one', 'en', 'both'], ['many', 'en', 'both']]);
    expect(both.dropped).toEqual([]);
  });

  it('come over when only the other one has them, also when nothing is known about the remaining one', () => {
    for (const target of [custom('a', {}), entry('a')]) {
      const {result, conflicts} = plan(target, custom('b', {one: textIn('pt', 'velho'), gone: textIn('en', 'x')}));
      expect([show(result, 'one'), show(result, 'gone'), conflicts]).toEqual([['pt: velho'], ['en: x'], []]);
    }
    expect(plan(custom('a', {one: textIn('en', 'old')}), entry('b')).result.customFields).toEqual({texts: {one: textIn('en', 'old')}});
  });

  it('with room for one text join two languages, each part in its own', () => {
    const [en, pt] = [custom('a', {one: textIn('en', 'old')}), custom('b', {one: textIn('pt', 'velho')})];
    const joined = plan(en, pt).result.customFields!.texts.one;
    expect(Object.keys(joined)).toEqual(['en']);
    expect(joined.en.spans.map(span => [span.ws, span.text])).toEqual([['en', 'old'], ['en', '; '], ['pt', 'velho']]);
    const chosen = plan(en, pt, {'entry|custom:one': 'source'});
    expect(show(chosen.result, 'one')).toEqual(['pt: velho']);
    expect(chosen.dropped).toMatchObject([{customFieldId: 'one', wsId: 'en', target: 'old', sourceWsId: 'pt'}]);
    // It is the same in any language
    expect(plan(en, custom('b', {one: textIn('pt', 'old')}))).toMatchObject({conflicts: [], result: en});
  });

  it('with room for one text keep the text before a recording, unless the user wants the recording', () => {
    const [text, recording] = [{one: textIn('en', 'old')}, {one: textIn(audio, 'a.wav')}];
    for (const [target, source, lost] of [[text, recording, 'source'], [recording, text, 'target']] as const) {
      const {result, dropped, conflicts} = plan(custom('a', target), custom('b', source));
      expect(show(result, 'one')).toEqual(['en: old']);
      expect(dropped).toMatchObject([{[lost]: 'a.wav', both: undefined}]);
      const chosen = plan(custom('a', target), custom('b', source), {[conflicts[0].key]: lost});
      expect(show(chosen.result, 'one')).toEqual([`${audio}: a.wav`]);
      expect(chosen.dropped).toHaveLength(1);
    }
    const two = plan(custom('a', recording), custom('b', {one: textIn(audio, 'b.wav')}));
    expect(show(two.result, 'one')).toEqual([`${audio}: a.wav`]);
    expect(two.dropped).toMatchObject([{source: 'b.wav'}]);
  });

  it('of meanings are joined when those are combined, and stay chosen when the words swap', () => {
    const word = (id: string, text: string) => entry(id, {senses: [sense(`${id}1`, id, {customFields: {texts: {one: textIn('en', text)}}})]});
    const state = new MergeState(word('a', 'old'), word('b', 'new'), customFields);
    expect(state.plan.result.senses.map(s => show(s, 'one'))).toEqual([['en: old'], ['en: new']]);
    state.combine('b1', 'a1');
    expect(state.plan.result.senses.map(s => show(s, 'one'))).toEqual([['en: old; new']]);
    state.choose('sense:b1|custom:one', 'source');
    state.swap();
    expect(state.plan.result.senses.map(s => [s.id, show(s, 'one')])).toEqual([['b1', ['en: new']]]);
    expect(mergeRequest(state.plan, state.target).result.senses[0].customFields).toEqual({texts: {one: textIn('en', 'new')}});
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
    expect(plan.result.senses.map(s => s.id)).toEqual(['a1', 'b2']);
    const [combined] = plan.result.senses;
    expect(combined.gloss).toEqual({en: 'house; home'});
    expect(combined.exampleSentences.map(e => [e.id, e.senseId])).toEqual([['e1', 'a1'], ['e2', 'a1']]);
    expect(combined.pictures.map(p => p.id)).toEqual(['p']);
    expect(plan.dropped).toMatchObject([{field: 'partOfSpeechId', target: 'noun', source: 'verb'}]);
    expect(plan.result.variants.map(v => [v.variantEntryId, v.mainSenseId])).toEqual([['v', 'a1'], ['w', 'a1']]);
  });

  it('keeps the first meaning of a group, also one of the source', () => {
    const plan = planMerge(target, source, {groups: [['b1', 'a1']]});
    expect(plan.result.senses.map(s => [s.id, s.entryId])).toEqual([['b1', 'a'], ['b2', 'a']]);
    expect(plan.result.senses[0].gloss).toEqual({en: 'home; house'});
  });

  it('has the text that was chosen, whichever word it is from', () => {
    const gloss = (keep: 'target' | 'source' | 'both', groups: string[][]) =>
      planMerge(target, source, {groups, choices: {'sense:b1|gloss|en': keep}}).result.senses.find(s => s.id === groups[0][0])!.gloss.en;
    expect(['target', 'source', 'both'].map(keep => gloss(keep as 'both', [['a1', 'b1']]))).toEqual(['house', 'home', 'house; home']);
    expect(planMerge(target, source, {groups: [['b1', 'b2']], choices: {'sense:b2|gloss|en': 'source'}}).result.senses[1].gloss.en).toBe('hut');
  });

  it('combines three', () => {
    const plan = planMerge(target, source, {groups: [['a1', 'b1', 'b2']]});
    expect(plan.result.senses.map(s => s.gloss)).toEqual([{en: 'house; home; hut'}]);
  });

  it('ignores groups with meanings that are gone', () => {
    expect(planMerge(target, source, {groups: [['a1', 'deleted']]}).result.senses).toHaveLength(3);
  });

  it.each([
    ['below the meaning that it was in, behind those of the other word', [['a', 'b']], 'a a1<a b1<a b11<b1 c'],
    ['below what it was in, when that stays', [], 'a a1<a c b b1<b b11<b1'],
    ['below the one above, when its own became part of it', [['b', 'b1']], 'a a1<a c b b11<b'],
    ['below the one that is left when that was below it', [['b11', 'b']], 'a a1<a c b11 b1<b11'],
    ['with those below it', [['a1', 'b1']], 'a a1<a b11<a1 c b'],
  ])('shows a subsense %s', (_, groups, expected) => {
    const withSubsenses = (names: string) => names.split(' ').map(name => name.split('<')).map(([id, parentSenseId]) => sense(id, id, {parentSenseId}));
    const {result} = planMerge(entry('t', {senses: withSubsenses('a a1<a c')}), entry('s', {senses: withSubsenses('b b1<b b11<b1')}), {groups});
    expect(result.senses.map(({id, parentSenseId}) => parentSenseId ? `${id}<${parentSenseId}` : id).join(' ')).toBe(expected);
  });
});

describe('nothing is lost without a word about it', () => {
  // Every text of both words is in the result or in `dropped`, whatever is chosen
  const texts = (e: IEntry) => [
    ...Object.values(e.lexemeForm), ...Object.values(e.citationForm), ...Object.values(e.note).map(asString),
    ...e.senses.flatMap(s => [...Object.values(s.gloss), ...Object.values(s.definition).map(asString), ...s.exampleSentences.map(x => x.id), ...s.semanticDomains.map(d => d.code)]),
    ...[e, ...e.senses].flatMap(o => Object.values(o.customFields?.texts ?? {})).flatMap(texts => Object.values(texts).map(asString)),
  ].flatMap(text => (text ?? '').split('; ')).filter(text => text);
  let seed = 1;
  const random = (n: number) => { seed = (seed * 48271) % 2147483647; return seed % n; };
  const word = () => ['house', 'House', 'home', 'hut; home', 'casa', '', ''][random(7)];
  const randomCustom = () => random(4) ? {texts: {
    ...random(2) && {one: textIn(['en', 'pt', 'en-Zxxx-x-audio'][random(3)], word() || 'house')}, ...random(2) && {many: {...textIn('en', word()), ...textIn('pt', word())}},
  }} : undefined;
  function randomEntry(id: string): IEntry {
    return entry(id, {
      lexemeForm: {seh: ['nyumba', 'Nyumba', 'nyumbà', ''][random(4)], ny: word()}, citationForm: {seh: word()}, note: {en: rich(word()), pt: rich(word())}, customFields: randomCustom(),
      senses: Array.from({length: random(4)}, (_, i) => sense(`${id}${i}`, word(), {
        definition: {en: rich(word())}, customFields: randomCustom(), partOfSpeechId: [undefined, 'noun', 'verb'][random(3)],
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
      const first = planMerge(a, b, {groups, customFields});
      const choices = Object.fromEntries(first.conflicts.map(c => [c.key, (['target', 'source', 'both'] as const)[random(3)]]));
      const plan = planMerge(a, b, {groups, choices, customFields});
      // Joining keeps one of two parts that differ only in case; the screen shows the joined text
      const after = new Set([...texts(plan.result), ...plan.dropped.flatMap(d => `${d.target}; ${d.source}`.split('; '))].map(t => t.toLowerCase()));
      for (const text of [...texts(a), ...texts(b)].map(t => t.trim().toLowerCase())) {
        // Domains with the same id count as the same one
        if (/^\d$/.test(text)) continue;
        // The message is only built when it is needed: that took most of the time
        if (!after.has(text)) expect.fail(JSON.stringify({text, a, b, groups, choices}));
      }
      // No part is there twice, unless one of the words already had it twice
      const repeated = (all: string[]) => all.filter((part, i) => part && all.indexOf(part) !== i);
      for (const {gloss, definition} of plan.result.senses) {
        for (const text of [gloss.en, asString(definition.en)]) expect(repeated((text ?? '').toLowerCase().split('; '))).toEqual([]);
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
    expect(state.plan.result.senses).toHaveLength(3);
    state.combine('b1', 'a1');
    expect(state.alike).toEqual([]);
    expect(state.plan.result.senses.map(s => s.id)).toEqual(['a1', 'a2']);
    state.separate('b1');
    expect(state.plan.result.senses).toHaveLength(3);
  });

  it('can still leave the citation form blank after a swap', () => {
    const state = new MergeState(entry('a', {citationForm: {}, senses: [sense('a1', 'x')]}), entry('b', {citationForm: {seh: 'kunyumba'}}));
    state.choose('entry|citationForm|seh', 'target');
    state.swap();
    expect(state.plan.conflicts).toMatchObject([{field: 'citationForm', target: 'kunyumba', source: '', keep: 'source'}]);
    expect(state.plan.result.citationForm).toEqual({});
    expect(state.plan.dropped).toHaveLength(1);
    state.choose('entry|citationForm|seh', 'target');
    expect(state.plan.result.citationForm).toEqual({seh: 'kunyumba'});
    state.swap();
    expect(state.plan.result.citationForm).toEqual({seh: 'kunyumba'});
  });

  it('keeps the choices when the words swap', () => {
    const state = new MergeState(a, b);
    state.combine('b1', 'a1');
    state.choose('entry|note|en', 'source');
    state.swap();
    expect(state.target.id).toBe('b');
    expect(state.plan.result.senses.map(s => s.id)).toEqual(['b1', 'a2']);
    expect(asString(state.plan.result.note.en)).toBe('two');
  });

  it('survives a change from elsewhere', () => {
    const state = new MergeState(a, b);
    state.combine('b1', 'a1');
    expect(state.refresh([a, b])).toBe(false);
    expect(state.refresh([a, {...b, senses: []}])).toBe(true);
    expect(state.plan.result.senses.map(s => s.id)).toEqual(['a1', 'a2']);
  });
});

describe('swapping', () => {
  const swap = (choices: MergeChoices, groups: string[][], newTarget: IEntry) => swapChoices(choices, groups, swapGroups(groups, newTarget));
  const b = entry('b', {senses: [sense('b1', ''), sense('b2', '')]});

  it('turns groups and choices round', () => {
    expect(swapGroups([['a1', 'b1', 'b2']], b)).toEqual([['b1', 'b2', 'a1']]);
    expect(swap({'entry|note|en': 'both', 'entry|lexemeForm|seh': 'target'}, [], b)).toEqual({'entry|note|en': 'both', 'entry|lexemeForm|seh': 'source'});
  });

  it('keeps the same value of a combined meaning', () => {
    expect(swap({'sense:b1|gloss|en': 'target', 'sense:a3|gloss|en': 'source'}, [['a1', 'b1'], ['a2', 'a3']], b))
      .toEqual({'sense:a1|gloss|en': 'source', 'sense:a3|gloss|en': 'source'});
    expect(swap({'sense:b1|gloss|en': 'target'}, [['a1', 'b1', 'b2']], b)).toEqual({});
  });
});

describe('formatting', () => {
  const bold = (text: string) => ({ws: 'en', text, bold: RichTextToggle.On});
  const note = (...spans: IRichSpan[]) => ({note: {en: {spans}}});

  it('stays when two texts are joined, also when they share a part', () => {
    const plan = planMerge(entry('a', note(bold('check'), {ws: 'en', text: ' tone; old'})), entry('b', note({ws: 'en', text: 'old; ask '}, bold('again'))));
    expect(plan.result.note.en.spans).toEqual([bold('check'), {ws: 'en', text: ' tone; old'}, {ws: 'en', text: '; '}, {ws: 'en', text: 'ask '}, bold('again')]);
  });

  it('is taken from the other word when the same text has none', () => {
    const [plain, formatted] = [entry('a', note({ws: 'en', text: 'check'})), entry('b', note(bold('check')))];
    expect(planMerge(plain, formatted).result.note.en.spans).toEqual([bold('check')]);
    expect(planMerge(formatted, plain).result.note.en.spans).toEqual([bold('check')]);
  });

  it('stays when only the text that the other one contains has it', () => {
    const [short, long] = [note(bold('check')), note({ws: 'en', text: 'ask; check'})];
    const joined = [bold('check'), {ws: 'en', text: '; '}, {ws: 'en', text: 'ask'}];
    expect(planMerge(entry('a', short), entry('b', long)).result.note.en.spans).toEqual(joined);
    expect(planMerge(entry('a', long), entry('b', short)).result.note.en.spans).toEqual(joined);
    expect(planMerge(entry('a', note({ws: 'en', text: 'check'})), entry('b', long)).result.note.en).toEqual(long.note.en);
    // Joining would drop a part that differs only in case, and text counts more
    const both = note({ws: 'en', text: 'check; Check'});
    expect(planMerge(entry('a', short), entry('b', both)).result.note.en).toEqual(both.note.en);
  });

  const lost = (a: object, b: object, choices = {}) =>
    planMerge(entry('a', a), entry('b', b), {choices}).lostFormatting.map(({field, wsId, text}) => ({field, wsId, text}));
  const italic = (text: string) => ({ws: 'en', text, italic: RichTextToggle.On});
  const plain = (text: string) => ({ws: 'en', text});

  it.each([
    ['the same text is formatted in another way', note(bold('check')), note(italic('check')), ['check']],
    ['only a part of the same text is', note(bold('check'), plain(' tone')), note(plain('check '), italic('tone')), ['check tone']],
    ['the longer text has formatting too', note(bold('ask'), plain('; check')), note(italic('check')), ['check']],
    ['the longer one is the other text', note(italic('check')), note(bold('ask'), plain('; check')), ['check']],
    ['two texts are joined that share a part', note(plain('old; tone')), note(bold('old'), plain('; ask')), ['old']],
    ['a part that differs in case is left out', note(bold('check')), note(plain('check; Check')), ['check']],
  ])('is listed as lost when %s', (_, a, b, texts) => {
    expect(lost(a, b)).toEqual(texts.map(text => ({field: 'note', wsId: 'en', text})));
  });

  it('is not listed when nothing of it is lost, or the whole text is', () => {
    expect(lost(note(bold('check')), note(bold('check')))).toEqual([]);
    expect(lost(note(bold('che'), bold('ck')), note(bold('check')))).toEqual([]);
    expect(lost(note(plain('check')), note(bold('check')))).toEqual([]);
    expect(lost(note(bold('check')), note({...plain('check'), fontFamily: undefined}))).toEqual([]);
    expect(lost(note(plain('old')), note(bold('new')))).toEqual([]);
    expect(lost(note(plain('old')), note(bold('new')), {'entry|note|en': 'target'})).toEqual([]);
    expect(lost(note(bold('old')), note(plain('new')), {'entry|note|en': 'source'})).toEqual([]);
  });

  it('is listed for combined meanings too', () => {
    const [a, b] = [bold('check'), italic('check')].map((span, i) => entry('ab'[i], {senses: [sense(`s${i}`, 'x', {definition: {en: {spans: [span]}}})]}));
    expect(planMerge(a, b, {groups: [['s0', 's1']]}).lostFormatting).toMatchObject([{field: 'definition', senseId: 's0', text: 'check'}]);
    expect(planMerge(a, b).lostFormatting).toEqual([]);
  });
});

describe('what is sent', () => {
  it('has the chosen values and combined meanings, and leaves links to the backend', () => {
    const target = entry('a', {senses: [sense('a1', 'house')], components: [component('a', 'c')], variants: [variant('v', 'a')]});
    const publishIn = [{id: 'p', name: {}, isMain: false}];
    const source = entry('b', {senses: [sense('b1', 'home'), sense('b2', 'hut')], components: [component('b', 'd')], complexForms: [component('x', 'b')], variants: [variant('w', 'b')], variantOf: [variant('b', 'm')], publishIn, note: {pt: rich('nota')}});
    const {result, combinedSenses} = mergeRequest(planMerge(target, source, {groups: [['a1', 'b1', 'b2']]}), target);
    expect(combinedSenses).toEqual({b1: 'a1', b2: 'a1'});
    expect(result.senses.map(s => [s.id, s.entryId, s.gloss])).toEqual([['a1', 'a', {en: 'house; home; hut'}]]);
    expect(asString(result.note.pt)).toBe('nota');
    for (const list of ['components', 'complexForms', 'variants', 'variantOf', 'publishIn'] as const) expect(result[list], list).toEqual(target[list]);
  });
});

describe('words that are linked through others', () => {
  const link = (from: string, to: string) => ({components: [component(from, to)]});
  const project = (...entries: IEntry[]) => ({getEntriesByIds: (ids: string[]) => Promise.resolve(entries.filter(({id}) => ids.includes(id)))});

  it('are found at any distance, in either direction', async () => {
    const [a, b, c, d] = [entry('a', link('a', 'c')), entry('b'), entry('c', {variantOf: [variant('c', 'd')]}), entry('d', link('d', 'b'))];
    expect(await areLinkedThroughOthers(project(a, b, c, d), a, b)).toBe(true);
    expect(await areLinkedThroughOthers(project(a, b, c, d), b, a)).toBe(true);
    expect(await areLinkedThroughOthers(project(a, b, c), a, b)).toBe(false);
  });

  it('are fine when only linked to each other, or already in a circle elsewhere', async () => {
    const [a, b] = [entry('a', {components: [component('a', 'b'), component('a', 'c')]}), entry('b')];
    const circle = [entry('c', link('c', 'd')), entry('d', link('d', 'c'))];
    expect(await areLinkedThroughOthers(project(a, b, ...circle), a, b)).toBe(false);
  });
});
