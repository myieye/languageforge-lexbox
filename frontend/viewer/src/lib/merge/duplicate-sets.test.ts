import {describe, expect, it} from 'vitest';
import {MorphTypeKind, type IEntry, type IEntryOutline, type IWritingSystem} from '$lib/dotnet-types';
import type {DuplicateCheckWritingSystems} from '$lib/entry-editor/duplicate-check/duplicate-check';
import {readDecisions, toDecision} from './duplicate-decisions';
import {findDuplicateSets, inSlices, similarityKeys, type DuplicateSet} from './duplicate-sets';
import {getMergeQueries, rankMergeCandidates} from './merge-candidates';
import {looksLikeSameMeaning, planMerge} from './merge-plan';
import {comparable, isSimilarForm, matchWords, sharedGlosses, whatDiffers} from './word-match';

const ws = (wsId: string) => ({wsId}) as IWritingSystem;
const writingSystems: DuplicateCheckWritingSystems = {
  vernacularNoAudio: [ws('v'), ws('v-ipa')],
  analysisNoAudio: [ws('en'), ws('fr')],
  headword: (entry, wsId) => entry.citationForm[wsId] || (entry.lexemeForm[wsId] && entry.morphType === MorphTypeKind.Suffix ? `-${entry.lexemeForm[wsId]}` : entry.lexemeForm[wsId]) || '',
};

type Form = string | Record<string, string>;
function word(id: string, form: Form, glosses: string[] = [], more: Partial<IEntryOutline> = {}): IEntryOutline {
  return {
    id, lexemeForm: typeof form === 'string' ? {v: form} : form, citationForm: {}, morphType: MorphTypeKind.Stem,
    senses: glosses.map(gloss => ({gloss: {en: gloss}})), ...more,
  };
}

function finish<T>(work: Generator<void, T>): T {
  for (;;) {
    const {done, value} = work.next();
    if (done) return value;
  }
}
function find(...words: IEntryOutline[]): DuplicateSet[] {
  return finish(findDuplicateSets(words.map(outline => comparable(outline, writingSystems))));
}
const summary = (sets: DuplicateSet[]) => sets.map(({kind, ids}) => [kind, ids.join()]);
const match = (a: IEntryOutline, b: IEntryOutline) => matchWords(comparable(a, writingSystems), comparable(b, writingSystems));

describe('sets of words that look alike', () => {
  it('has those with the same gloss first: identical words, then other case or accents, then similar words', () => {
    expect(summary(find(
      word('1', 'talimo', ['river']), word('2', 'talimos', ['River']),
      word('3', 'kóba', ['arm']), word('4', 'Koba', ['leg']),
      word('5', 'zunu', ['a']), word('6', 'zunu', ['b']),
      word('7', 'bemi', ['x']), word('8', 'bemi', ['x']),
      word('9', 'alone', ['y']),
      word('a', 'Gopa', ['z']), word('b', 'gopa', ['z']),
    ))).toEqual([['same-word', '7,8'], ['spelling', 'a,b'], ['similar', '1,2'], ['same-word', '5,6'], ['spelling', '3,4']]);
  });

  it('has the more likely first among those without the same gloss', () => {
    const noun = (id: string, form: string, gloss: string, pos: string) => word(id, form, [], {senses: [{gloss: {en: gloss}, partOfSpeechId: pos}]});
    expect(find(
      word('1', 'bemi', ['house']), word('2', 'bemi', ['to run']),
      noun('3', 'dali', 'chief', 'noun'), noun('4', 'dali', 'chief', 'adjective'),
      word('5', 'fowi', ['lemon']), word('6', 'fowi', ['lemon tree']),
      word('7', 'gupa'), word('8', 'gupa', ['arm']),
      word('9', 'aloko', ['to be']), word('a', 'aloko', ['to go']),
    ).map(({ids}) => ids.join())).toEqual(['3,4', '5,6', '7,8', '9,a', '1,2']);
  });

  it('has affixes after all words, in the same order, because their glosses are often only a number', () => {
    const suffix = {morphType: MorphTypeKind.Suffix};
    const sets = find(
      word('1', 'ma', ['6'], suffix), word('2', 'ma', ['6'], suffix), word('3', 'bu', ['7'], suffix), word('4', 'bu', ['8'], suffix),
      word('5', 'zunu', ['a']), word('6', 'zunu', ['b']), word('7', 'Koba', ['c']), word('8', 'koba', ['d']),
    );
    expect(sets.map(({kind, isAffix, ids}) => [kind, isAffix, ids.join()]))
      .toEqual([['same-word', false, '5,6'], ['spelling', false, '7,8'], ['same-word', true, '1,2'], ['same-word', true, '3,4']]);
  });

  it('is not sure about accents when only the identical words in the set share a gloss', () => {
    expect(find(word('1', 'mala', ['x']), word('2', 'mala', ['x']), word('3', 'malá', ['y'])).map(({kind, likely}) => [kind, likely]))
      .toEqual([['same-word', true], ['spelling', false]]);
  });

  it('keeps words with another accent out of the set of identical words', () => {
    const sets = find(word('1', 'mala'), word('2', 'mala'), word('3', 'malá'));
    expect(summary(sets)).toEqual([['same-word', '1,2'], ['spelling', '1,2,3']]);
  });

  it('lists a set once when it looks the same in two writing systems', () => {
    expect(summary(find(word('1', {'v': 'pali', 'v-ipa': 'pali'}), word('2', {'v': 'pali', 'v-ipa': 'pali'}), word('3', {'v': 'pali'})))).toEqual([['same-word', '1,2,3']]);
  });

  it('never compares different writing systems', () => {
    expect(find(word('1', {'v': 'pali'}), word('2', {'v': 'other', 'v-ipa': 'pali'}))).toEqual([]);
  });

  it('never puts a stem and an affix together, because they cannot be merged', () => {
    const suffix = {morphType: MorphTypeKind.Suffix, citationForm: {v: 'ka'}};
    expect(find(word('1', 'ka', ['go']), word('2', 'ka', ['go'], suffix))).toEqual([]);
    expect(summary(find(word('2', 'ka', [], suffix), word('3', 'ka', [], suffix)))).toEqual([['same-word', '2,3']]);
  });

  it('ignores words without a form, and glosses that say nothing', () => {
    expect(find(word('1', ''), word('2', ' '), word('3', 'talimo', ['?']), word('4', 'talimos', ['?']))).toEqual([]);
  });

  it('needs the same gloss in the same language, and no other part of speech, for similar words', () => {
    const gloss = (more: object) => ({senses: [{gloss: {en: 'work'}, ...more}]});
    expect(match(word('1', 'talimo', ['work']), word('2', 'talima', ['works']))).toBeUndefined();
    expect(match(word('1', 'talimo', [], {senses: [{gloss: {en: 'pain'}}]}), word('2', 'talima', [], {senses: [{gloss: {fr: 'pain'}}]}))).toBeUndefined();
    expect(match(word('1', 'talimo', [], gloss({partOfSpeechId: 'noun'})), word('2', 'talima', [], gloss({partOfSpeechId: 'verb'})))).toBeUndefined();
    expect(match(word('1', 'talimo', [], gloss({partOfSpeechId: 'noun'})), word('2', 'talima', [], gloss({})))).toBe('similar');
    expect(match(word('1', 'talimo', ['rest; work']), word('2', 'talima', ['Work']))).toBe('similar');
  });

  it('does not compare words by a gloss that half the dictionary has', () => {
    const letters = 'bdfghklmnprstvwz';
    const words = Array.from({length: 60}, (_, i) => word(`${i}`, `talo${letters[i % 16]}${letters[Math.floor(i / 16)]}`, ['unknown']));
    expect(find(...words)).toEqual([]);
    expect(find(...words.slice(0, 40))).not.toEqual([]);
  });

  it('gives the same sets for any order of the words', () => {
    const words = randomWords(150);
    const sets = find(...words);
    expect(sets.length).toBeGreaterThan(10);
    const shuffled = find(...words.toReversed());
    expect(shuffled).toEqual(sets);
  });

  it('finds every pair that matches, and nothing else', () => {
    for (let round = 0; round < 20; round++) {
      const words = randomWords(60, round);
      const sets = find(...words);
      for (const [i, a] of words.entries()) {
        for (const b of words.slice(i + 1)) {
          const together = sets.filter(({ids}) => ids.includes(a.id) && ids.includes(b.id)).map(({kind}) => kind);
          const kind = match(a, b);
          if (kind) expect(together, `${JSON.stringify(a)} ${JSON.stringify(b)}`).toContain(kind);
          else if (together.length) expect(together).not.toContain('same-word');
        }
      }
      // In each set, every word has a reason to be there
      for (const {kind, ids} of sets) {
        const members = words.filter(({id}) => ids.includes(id));
        for (const member of members) expect(members.some(other => other !== member && match(member, other))).toBe(true);
        expect(members.some((member, i) => members.slice(i + 1).some(other => match(member, other) === kind))).toBe(true);
      }
    }
  });
});

describe('scripts', () => {
  it.each([
    ['composed and decomposed', 'kóba', 'ko\u0301ba', 'same-word'],
    ['tone marks', 'ɓàŋ', 'ɓáŋ', 'spelling'],
    ['Cyrillic case', 'Дом', 'дом', 'spelling'],
    ['Greek final sigma', 'λόγος', 'ΛΌΓΟΣ', 'spelling'],
    ['Arabic short vowels', 'كَتب', 'كتب', 'spelling'],
    ['Adlam case', '𞤀𞤣', '𞤢𞤣', 'spelling'],
    ['spaces', 'tali  mo', ' tali mo', 'same-word'],
    // These marks are vowels: without them the words are the same, but nobody would call that an accent
    ['Thai vowels', 'กิน', 'กุน', undefined],
    ['Thai tone marks', 'ไก่', 'ไก้', undefined],
    ['Devanagari vowels', 'कुल', 'कूल', undefined],
    ['Japanese voiced letters', 'かき', 'がき', undefined],
    ['other letters', 'ɓaŋ', 'baŋ', undefined],
  ])('%s', (_, a, b, kind) => {
    expect(match(word('1', a), word('2', b))).toBe(kind);
    expect(find(word('1', a), word('2', b)).map(set => set.kind)).toEqual(kind ? [kind] : []);
  });

  it('says what differs', () => {
    expect(whatDiffers('Koba', 'koba')).toEqual({letterCase: true, accents: false});
    expect(whatDiffers('kóba', 'koba')).toEqual({letterCase: false, accents: true});
    expect(whatDiffers('Kóba', 'koba')).toEqual({letterCase: true, accents: true});
  });
});

describe('similar forms', () => {
  it.each([
    ['talimo', 'talimos', true], ['talimo', 'atalimo', true], ['talimo', 'talima', true], ['talimo', 'tlimo', true],
    ['talimo', 'tolima', false], ['talimo', 'taliminiu', false], ['tali', 'talimosu', false],
    // Too short for one letter to say much
    ['bal', 'bol', false], ['a', 'an', false], ['ba', 'bat', true],
    // Letters that count as two in a string
    ['𞤢', '𞤢𞤣', false], ['𞤢𞤣𞤢𞤣', '𞤢𞤣𞤢𞤣𞤢𞤣𞤢', true], ['𞤢𞤣𞤢𞤣', '𞤢𞤣𞤢𞤣𞤢𞤣𞤢𞤣', false],
  ])('%s and %s: %s', (a, b, similar) => {
    expect(isSimilarForm(a, b)).toBe(similar);
    expect(isSimilarForm(b, a)).toBe(similar);
  });

  it('always share a key', () => {
    const latin = randomWords(400).map(({lexemeForm}) => lexemeForm.v).filter(form => form);
    const forms = [...latin, ...latin.slice(0, 200).map(form => form.replaceAll('b', '𞤣').replaceAll('a', '𞤢'))];
    let pairs = 0;
    for (const a of forms) {
      for (const b of forms) {
        if (!isSimilarForm(a, b)) continue;
        pairs++;
        expect(similarityKeys(a).some(key => similarityKeys(b).includes(key)), `${a} ${b}`).toBe(true);
      }
    }
    expect(pairs).toBeGreaterThan(1000);
  });
});

const asEntry = (outline: IEntryOutline) => ({...outline, components: [], complexForms: [], variantOf: [], variants: []}) as unknown as IEntry;

it('the picker of "Merge with another word" also knows words by their lexeme form', () => {
  const kindOf = (lexemeForm: string) => {
    const [own, other] = [word('1', 'talimo', ['x'], {citationForm: {v: 'patalimo'}}), word('2', lexemeForm, ['x'], {citationForm: {v: 'patalima'}})].map(asEntry);
    return rankMergeCandidates(own, [[other]], getMergeQueries(own, writingSystems), writingSystems)[0].kind;
  };
  expect(['talimo', 'Talimo', 'talima'].map(kindOf)).toEqual(['same-word', 'spelling', 'similar-word']);
});

it('the picker of "Merge with another word" says the same about every pair in the list', () => {
  const words = randomWords(150).map(asEntry);
  const order = ['same-word', 'spelling', 'similar-word', 'same-meaning'];
  const labels = {'same-word': 'same-word', 'spelling': 'spelling', 'similar': 'similar-word'};
  let compared = 0;
  for (const entry of words) {
    const candidates = rankMergeCandidates(entry, [words], getMergeQueries(entry, writingSystems), writingSystems);
    for (const other of words) {
      const kind = other !== entry && match(entry, other);
      if (!kind) continue;
      compared++;
      const inPicker = candidates.find(candidate => candidate.entry.id === other.id)!.kind;
      expect(order.indexOf(inPicker)).toBeLessThanOrEqual(order.indexOf(labels[kind]));
      // The picker also looks at the lexeme forms under the citation forms, and across writing systems
      if (![entry, other].some(({lexemeForm, citationForm}) => citationForm.v || lexemeForm['v-ipa'])) expect(inPicker).toBe(labels[kind]);
    }
  }
  expect(compared).toBeGreaterThan(100);
});

it('never lists a pair that the merge page refuses, and shares its idea of the same meaning', () => {
  const words = randomWords(80).map(outline => ({
    ...outline, literalMeaning: {}, note: {}, homographNumber: 0, components: [], complexForms: [], complexFormTypes: [], variantOf: [], variants: [], publishIn: [],
    senses: outline.senses.map((sense, i) => ({...sense, id: `${outline.id}-${i}`, definition: {}, semanticDomains: [], exampleSentences: [], pictures: []})),
  }) as unknown as IEntry);
  for (const [i, a] of words.entries()) {
    for (const b of words.slice(i + 1)) {
      if (match(a, b)) expect(planMerge(a, b).problem).toBeUndefined();
      if (sharedGlosses(comparable(a, writingSystems), comparable(b, writingSystems)).length) {
        expect(a.senses.some(sense => b.senses.some(other => looksLikeSameMeaning(sense, other)))).toBe(true);
      }
    }
  }
});

describe('decisions', () => {
  const [a, b, c] = [word('1', 'zunu', ['x']), word('2', 'zunu', ['y']), word('3', 'zunu', ['z'])];
  const only = (...words: IEntryOutline[]) => find(...words)[0];
  const statusAfter = (decided: DuplicateSet, now: DuplicateSet) => readDecisions([toDecision(decided, 'different')])(now);

  it('hold when nothing changed, or something that did not matter', () => {
    expect(statusAfter(only(a, b), only(b, a))).toBe('different');
    expect(statusAfter(only(a, b), only(a, word('2', 'zunu', ['changed gloss'])))).toBe('different');
  });
  it('hold for the rest when a word is gone', () => {
    expect(statusAfter(only(a, b, c), only(a, c))).toBe('different');
  });
  it('hold for similar words when they get another gloss in common', () => {
    const similar = (...glosses: string[]) => only(word('1', 'talimo', glosses), word('2', 'talima', glosses));
    expect(similar('x', 'y').kind).toBe('similar');
    expect(statusAfter(similar('x', 'y'), similar('y', 'x'))).toBe('different');
    expect(statusAfter(similar('y'), similar('x', 'y'))).toBe('different');
  });
  it('hold when the writing systems get another order', () => {
    const both = {'v': 'zunu', 'v-ipa': 'zuːnu'};
    const set = (systems: DuplicateCheckWritingSystems) => finish(findDuplicateSets([word('1', both), word('2', both)].map(outline => comparable(outline, systems))))[0];
    expect(statusAfter(set(writingSystems), set({...writingSystems, vernacularNoAudio: writingSystems.vernacularNoAudio.toReversed()}))).toBe('different');
  });
  it('do not hold when a word joins or its form changes', () => {
    expect(statusAfter(only(a, b), only(a, b, c))).toBe('check');
    const spelled = (form: string) => word('2', {'v': 'zunu', 'v-ipa': form});
    expect(statusAfter(only(a, spelled('zunu')), only(a, spelled('zuunu')))).toBe('check');
  });
  it('about accents say nothing about identical words', () => {
    const [same, spelling] = find(a, b, word('3', 'zúnu'));
    expect([same.kind, spelling.kind]).toEqual(['same-word', 'spelling']);
    expect(statusAfter(spelling, same)).toBe('check');
    expect(statusAfter(same, spelling)).toBe('check');
  });
  it('are short, also for a set of hundreds', () => {
    const many = Array.from({length: 300}, (_, i) => word(`${i}`, 'zunu'));
    const decision = toDecision(only(...many), 'later');
    expect(decision.length).toBeLessThan(200);
    expect(readDecisions([decision])(only(...many))).toBe('later');
    expect(readDecisions([decision])(only(...many.slice(1)))).toBe('check');
  });
  it('"not duplicates" wins over "later"', () => {
    const set = only(a, b);
    expect(readDecisions([toDecision(set, 'later'), toDecision(set, 'different')])(set)).toBe('different');
  });
});

describe('a large dictionary', () => {
  it('of 30,000 words never blocks for long', async () => {
    const words = largeDictionary(30_000).map(outline => comparable(outline, writingSystems));
    let longest = 0;
    const work = findDuplicateSets(words);
    function* timed() {
      for (;;) {
        const start = performance.now();
        const {done, value} = work.next();
        longest = Math.max(longest, performance.now() - start);
        if (done) return value;
        yield;
      }
    }
    const start = performance.now();
    const sets = await inSlices(timed());
    console.info(`${sets?.length} sets in ${Math.round(performance.now() - start)} ms, longest step ${Math.round(longest)} ms`);
    expect(sets!.length).toBeGreaterThan(1000);
    // Generous, for a loaded machine: it takes a few milliseconds
    expect(longest).toBeLessThan(500);
  }, 60_000);

  it('stops when the words changed meanwhile', async () => {
    const words = largeDictionary(5000).map(outline => comparable(outline, writingSystems));
    let slices = 0;
    expect(await inSlices(findDuplicateSets(words), () => slices++ < 1)).toBeUndefined();
  });
});

function randomizer(seed: number) {
  let state = seed + 1;
  return (count: number) => {
    state = Math.imul(state ^ (state >>> 15), 0x2c1b3c6d) + 0x9e3779b9 | 0;
    return (state >>> 8) % count;
  };
}

/** Few letters, so that many look alike */
function randomWords(count: number, seed = 0): IEntryOutline[] {
  const next = randomizer(seed);
  const pick = (text: string) => [...text][next([...text].length)];
  const form = () => Array.from({length: 1 + next(5)}, () => pick('bbkkl') + pick('aaaáAo')).join('');
  return Array.from({length: count}, (_, i) => word(`${i}`, {'v': next(20) ? form() : '', ...next(4) ? {} : {'v-ipa': form()}}, [], {
    morphType: next(8) ? MorphTypeKind.Stem : MorphTypeKind.Suffix,
    citationForm: next(6) ? {} : {v: form()},
    senses: Array.from({length: next(3)}, () => ({gloss: {en: pick('xyz'), ...next(3) ? {} : {fr: pick('xy')}}, ...next(2) ? {} : {partOfSpeechId: pick('nv')}})),
  }));
}

function largeDictionary(count: number): IEntryOutline[] {
  const next = randomizer(7);
  const pick = (text: string) => text[next(text.length)];
  const form = () => Array.from({length: 2 + next(3)}, () => pick('bdgklmnprstwz') + pick('aeiou')).join('');
  return Array.from({length: count}, (_, i) => word(`${i}`, form(), [`gloss ${next(8000)}`, `gloss ${next(8000)}`]));
}
