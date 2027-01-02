import type {ILetterUse} from '$lib/dotnet-types';

/** A letter needs this many words, so a typing mistake doesn't become a button. */
const MIN_WORDS = 2;
/** A mark on more letters than this gets a button of its own (◌́) instead of one per letter (á, é). */
const MAX_LETTERS_PER_MARK = 2;
const MAX_LETTERS = 24;

export const MARK_BASE = '\u25CC';

// What the ordinary keyboard of each script types. People who write Arabic or Russian script have that keyboard.
const KEYBOARD_LETTERS = new Set(
  'абвгдеёжзийклмнопрстуфхцчшщъыьэюя' + 'ءآأؤإئابةتثجحخدذرزسشصضطظعغفقكلمنهوىي'.normalize('NFC'),
);

// Any other script (Thai, Tamil, Ethiopic) needs its own keyboard to write at all, so a few buttons don't help.
const SUPPORTED_LETTER = /(?=\p{L})[\p{Script=Latin}\p{Script=Cyrillic}\p{Script=Arabic}]/u;
const LATIN_OR_CYRILLIC = /[\p{Script=Latin}\p{Script=Cyrillic}]/u;
/** Letters that no script owns (ʼ ʔ ː) and the curly quotes, which many orthographies use as a letter. */
const SHARED_LETTER = /[\p{Lm}\u2018\u2019]/u;

function isOnKeyboard(letter: string): boolean {
  return /^\p{ASCII}$/u.test(letter) || KEYBOARD_LETTERS.has(letter.normalize('NFC'));
}

/**
 * Those of the used letters that an ordinary keyboard lacks, in alphabetical order, marks last.
 * A mark is returned on a dotted circle: see {@link textToInsert}.
 */
export function pickSpecialLetters(used: Iterable<ILetterUse>): string[] {
  const words = new Map<string, number>();
  for (const {letter, wordCount} of used) words.set(letter, (words.get(letter) ?? 0) + wordCount);
  if (![...words.keys()].some((letter) => SUPPORTED_LETTER.test(letter))) return [];

  const found: [letter: string, words: number][] = [];
  const marks = new Map<string, [letter: string, words: number][]>();
  for (const [letter, wordCount] of words) {
    if (wordCount < MIN_WORDS || isOnKeyboard(letter)) continue;
    const base = String.fromCodePoint(letter.codePointAt(0)!);
    if (letter === base) {
      if (SUPPORTED_LETTER.test(letter) || SHARED_LETTER.test(letter)) found.push([letter, wordCount]);
    } else if (LATIN_OR_CYRILLIC.test(base)) {
      const mark = [...letter].at(-1)!;
      marks.set(mark, [...(marks.get(mark) ?? []), [letter, wordCount]]);
    } else if (SUPPORTED_LETTER.test(base) && [...letter.normalize('NFC')].length === 1) {
      found.push([letter, wordCount]); // an Arabic letter such as ۂ
    }
  }
  for (const [mark, letters] of marks) {
    if (letters.length <= MAX_LETTERS_PER_MARK) found.push(...letters);
    else found.push([MARK_BASE + mark, letters.reduce((sum, [, count]) => sum + count, 0)]);
  }

  const isMark = (letter: string) => letter.startsWith(MARK_BASE);
  return found
    .sort((a, b) => b[1] - a[1])
    .slice(0, MAX_LETTERS)
    .map(([letter]) => letter.normalize('NFC'))
    .sort((a, b) => Number(isMark(a)) - Number(isMark(b)) || a.localeCompare(b));
}

/** A mark goes on the letter before the cursor, so it is inserted without its dotted circle. */
export function textToInsert(letter: string): string {
  return letter.startsWith(MARK_BASE) ? letter.slice(MARK_BASE.length) : letter;
}

export function toCapital(letter: string, wsId: string): string {
  try {
    return letter.toLocaleUpperCase(wsId);
  } catch {
    return letter.toUpperCase(); // FieldWorks allows tags that JavaScript rejects
  }
}

/** Which of the letters the text has more of than before, whichever way they are composed. */
export function lettersAdded(before: string, after: string, letters: string[]): string[] {
  const count = (text: string, letter: string) =>
    text.toLowerCase().normalize('NFD').split(textToInsert(letter).normalize('NFD')).length;
  return letters.filter((letter) => count(after, letter) > count(before, letter));
}
