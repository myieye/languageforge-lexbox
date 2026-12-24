import {SortField, type IEntryLetter} from '$lib/dotnet-types';
import type {EntryResults} from '$lib/services/entry-loader-service.svelte';

/** Fewer entries than this take only a screen or two of scrolling. */
const MIN_ENTRIES = 30;
const MIN_LETTERS = 3;
/** No alphabet has more. Syllabaries do, and scripts such as Chinese, with a "letter" for nearly every word. */
const MAX_ALPHABET = 80;
/** Of a syllabary, such as the Ethiopic one. */
const MAX_LETTERS = 300;
const MIN_ENTRIES_PER_SYLLABLE = 5;

/** Only a list in headword order has its words grouped by letter. */
export function canHaveLetterBar(results: EntryResults | undefined): boolean {
  return results?.query.sort?.field === SortField.Headword && results.count >= MIN_ENTRIES;
}

export function isUsefulLetterBar(letters: IEntryLetter[], entryCount: number): boolean {
  if (letters.length <= MAX_ALPHABET) return letters.length >= MIN_LETTERS;
  return letters.length <= MAX_LETTERS && entryCount >= letters.length * MIN_ENTRIES_PER_SYLLABLE;
}

const KOREAN_INITIALS = 'ㄱㄲㄴㄷㄸㄹㅁㅂㅃㅅㅆㅇㅈㅉㅊㅋㅌㅍㅎ';

function capitalize(letter: string, locale?: string): string {
  // few fonts have the Georgian capitals, and Georgian doesn't start words with them
  if (/^\p{Script=Georgian}/u.test(letter)) return letter;
  // The backend has the form that joins a vowel, which fonts draw off-center when it stands alone.
  const koreanInitial = KOREAN_INITIALS[letter.charCodeAt(0) - 0x1100];
  if (koreanInitial) return koreanInitial;
  const [first, ...rest] = letter;
  const capital = first.toLocaleUpperCase(locale);
  // ß has no capital of one character
  return ([...capital].length === 1 ? capital : first) + rest.join('').toLocaleLowerCase(locale);
}

/** What the bar shows for each letter: capitalized, and # for the words before the first letter. */
export function letterLabels(letters: IEntryLetter[], wsId?: string): string[] {
  let locale = wsId;
  try {
    Intl.getCanonicalLocales(wsId);
  } catch {
    locale = undefined;
  }
  const labels = letters.map(({letter}) => letter ? capitalize(letter, locale) : '#');
  // An alphabet can have i and ı without its locale knowing, and both would become I.
  return labels.map((label, i) => labels.indexOf(label) === labels.lastIndexOf(label) ? label : letters[i].letter || label);
}

/** The position in `letters` of the letter that a row of the list belongs to. */
export function letterOfRow(letters: IEntryLetter[], row: number): number {
  return Math.max(0, letters.findLastIndex(({index}) => index <= row));
}
