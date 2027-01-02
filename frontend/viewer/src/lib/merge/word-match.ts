import type {IEntryOutline} from '$lib/dotnet-types';
import {isSimilarWord, type DuplicateCheckWritingSystems} from '$lib/entry-editor/duplicate-check/duplicate-check';
import {AFFIXES} from '$project/data/morph-type-groups';
import type {ReadonlyDeep} from 'type-fest';

/**
 * The rules for what makes two words look like the same one. The picker of "Merge with another word" and the list of possible
 * duplicates both use them. None of them proves anything: homographs are often different words.
 */

/** Strongest first. 'similar' also has the same gloss, because a similar form alone says too little. */
export type WordMatchKind = 'same-word' | 'spelling' | 'similar';

export interface ComparableForm {
  wsId: string;
  exact: string;
  folded: string;
}
export interface ComparableMeaning {
  partOfSpeechId?: string;
  /** Each gloss with its writing system. "house; home" is two. */
  glosses: string[];
}
export interface ComparableWord {
  id: string;
  isAffix: boolean;
  /** The headword in each writing system that has one */
  forms: ComparableForm[];
  meanings: ComparableMeaning[];
}

// Marks that every script shares: accents, tone marks, Arabic short vowels. Search ignores all nonspacing marks, but
// in Thai or Devanagari many of those are vowels, and without them whole families of words would look the same.
// Nor the marks of voiced Japanese letters.
const ACCENTS = /(?![\u3099\u309A])(?=\p{Script=Inherited})\p{Mn}/gu;

function normalize(text: string): string {
  return text.normalize('NFC').trim().replace(/\s+/gu, ' ');
}
function lower(text: string): string {
  // By word position toLowerCase picks ς or σ
  return text.toLowerCase().replaceAll('ς', 'σ');
}
function withoutAccents(text: string): string {
  return text.normalize('NFD').replace(ACCENTS, '').normalize('NFC');
}
function fold(text: string): string {
  return withoutAccents(lower(text));
}

export function comparable(word: ReadonlyDeep<IEntryOutline>, writingSystems: DuplicateCheckWritingSystems): ComparableWord {
  return {
    id: word.id,
    isAffix: AFFIXES.includes(word.morphType),
    forms: writingSystems.vernacularNoAudio.flatMap(({wsId}) => {
      const exact = normalize(writingSystems.headword(word, wsId));
      return exact ? [{wsId, exact, folded: fold(exact)}] : [];
    }),
    meanings: word.senses.map(sense => ({
      partOfSpeechId: sense.partOfSpeechId || undefined,
      glosses: writingSystems.analysisNoAudio.flatMap(({wsId}) => (sense.gloss[wsId] ?? '').split(';')
        .map(part => fold(normalize(part)))
        // Not "?" or "-"
        .filter(part => /[\p{L}\p{N}]/u.test(part))
        .map(part => `${wsId}:${part}`)),
    })),
  };
}

/** Two texts that differ in case or accents, but nothing else */
export function whatDiffers(a: string, b: string): {letterCase: boolean; accents: boolean} {
  return {
    letterCase: withoutAccents(a) !== withoutAccents(b),
    accents: lower(a) !== lower(b),
  };
}

function pairForms(a: ComparableWord, b: ComparableWord): [ComparableForm, ComparableForm][] {
  return a.forms.flatMap(form => {
    const other = b.forms.find(({wsId}) => wsId === form.wsId);
    return other ? [[form, other] as [ComparableForm, ComparableForm]] : [];
  });
}

/** The writing systems in which both have a form, and not the same one */
export function differentForms(a: ComparableWord, b: ComparableWord): [ComparableForm, ComparableForm][] {
  return pairForms(a, b).filter(([form, other]) => form.exact !== other.exact);
}

/** The glosses that the two share in meanings that aren't different parts of speech */
export function sharedGlosses(a: ComparableWord, b: ComparableWord, anyPartOfSpeech = false): string[] {
  return a.meanings.flatMap(own => b.meanings
    .filter(other => anyPartOfSpeech || !own.partOfSpeechId || !other.partOfSpeechId || own.partOfSpeechId === other.partOfSpeechId)
    .flatMap(other => own.glosses.filter(gloss => other.glosses.includes(gloss))));
}

/** The same gloss as another part of speech, a longer word in both glosses, or a word without any */
export function hasRelatedMeaning(a: ComparableWord, b: ComparableWord): boolean {
  const [own, others] = [a, b].map(({meanings}) => meanings.flatMap(({glosses}) => glosses));
  if (!own.length || !others.length || sharedGlosses(a, b, true).length) return true;
  const parts = new Set(others.flatMap(longWords));
  return own.flatMap(longWords).some(part => parts.has(part));
}

function longWords(gloss: string): string[] {
  const start = gloss.indexOf(':') + 1;
  return (gloss.slice(start).match(/[\p{L}\p{M}\p{N}]{4,}/gu) ?? []).map(part => gloss.slice(0, start) + part);
}

/** One contains the other with up to three letters more, or a single letter differs */
export function isSimilarForm(a: string, b: string): boolean {
  const [own, others] = [[...a], [...b]];
  if (Math.min(own.length, others.length) < 2) return false;
  return isSimilarWord(a, b) || isOneLetterApart(own, others);
}

/** Below this, a single letter makes too much of the word */
export const MIN_LENGTH_FOR_ONE_LETTER = 4;

function isOneLetterApart(a: string[], b: string[]): boolean {
  if (Math.min(a.length, b.length) < MIN_LENGTH_FOR_ONE_LETTER || Math.abs(a.length - b.length) > 1) return false;
  let start = 0;
  while (start < a.length && a[start] === b[start]) start++;
  let end = 0;
  while (end < Math.min(a.length, b.length) - start && a[a.length - 1 - end] === b[b.length - 1 - end]) end++;
  return Math.max(a.length, b.length) - start - end <= 1;
}

/** Why these two may be the same word, or nothing. A stem and an affix can't be merged, so they never match. */
export function matchWords(a: ComparableWord, b: ComparableWord): WordMatchKind | undefined {
  if (a.isAffix !== b.isAffix) return undefined;
  const forms = pairForms(a, b);
  if (forms.some(([form, other]) => form.exact === other.exact)) return 'same-word';
  if (forms.some(([form, other]) => form.folded === other.folded)) return 'spelling';
  if (forms.some(([form, other]) => isSimilarForm(form.folded, other.folded)) && sharedGlosses(a, b).length) return 'similar';
  return undefined;
}
