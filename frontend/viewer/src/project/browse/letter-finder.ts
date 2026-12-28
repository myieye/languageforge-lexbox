import {SortField, type IEntryLetter} from '$lib/dotnet-types';
import type {EntryResults} from '$lib/services/entry-loader-service.svelte';

/** Fewer entries than this take only a screen or two of scrolling. */
const MIN_ENTRIES = 30;
export const MIN_LETTERS = 3;
/** No alphabet has more. A script such as Chinese can have a "letter" for nearly every word. */
const MAX_LETTERS = 100;
const THINNED_OUT = 60;

/** Only a list in headword order has its words grouped by letter. */
export function canFindLetters(results: EntryResults | undefined): boolean {
  return results?.query.sort?.field === SortField.Headword && results.count >= MIN_ENTRIES;
}

/**
 * Too many letters to look through become evenly spaced ones, like the guide words of a printed dictionary.
 * Only the Chinese characters, if there are few other letters, so that a Japanese list keeps its kana.
 */
export function thinOut(letters: IEntryLetter[]): IEntryLetter[] {
  if (letters.length <= MAX_LETTERS) return letters;
  const han = letters.filter(({letter}) => /^\p{Script=Han}/u.test(letter));
  const many = new Set(letters.length - han.length <= MAX_LETTERS / 2 ? han : letters);
  const step = Math.ceil(many.size / THINNED_OUT);
  let i = 0;
  return letters.filter(letter => !many.has(letter) || i++ % step === 0);
}

/** Where `letter` starts now. If its last word is gone: the next letter still there, in the order it was `shown` in. */
export function sameOrNextLetter(letter: string, shown: IEntryLetter[], letters: IEntryLetter[]): IEntryLetter | undefined {
  // Which of its words a letter was read off can change, and with it the case. But a Chinese list can have both A and a.
  const find = (wanted: string) => letters.find(({letter: l}) => l === wanted)
    ?? letters.find(({letter: l}) => l.toLowerCase() === wanted.toLowerCase());
  for (const cell of shown.slice(shown.findIndex(({letter: l}) => l === letter))) {
    const found = find(cell.letter);
    if (found) return found;
  }
  return letters.at(-1);
}

/** Characters as a reader counts them, so not the marks on them. */
function characterCount(text: string): number {
  return [...text.normalize('NFC')].filter(char => !/\p{M}/u.test(char)).length;
}

/** Long digraphs are written smaller, so that they fit the same button. */
export function letterSize(label: string): string {
  const length = characterCount(label);
  return length > 4 ? 'text-xs' : length > 2 ? 'text-base' : 'text-xl';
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

/** How each letter is shown: capitalized, and # for the words before the first letter. */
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
