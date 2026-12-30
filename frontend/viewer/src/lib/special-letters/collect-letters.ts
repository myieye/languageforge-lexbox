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
const MARK = /\p{M}/u;
const CLUSTER = /\P{M}\p{M}*/gu;

function increment<K>(counts: Map<K, number>, key: K): void {
  counts.set(key, (counts.get(key) ?? 0) + 1);
}

function isOnKeyboard(letter: string): boolean {
  return letter <= '\u007F' || KEYBOARD_LETTERS.has(letter);
}

/**
 * The letters these words use that an ordinary keyboard lacks, in alphabetical order, marks last.
 * A mark is returned on a dotted circle: see {@link textToInsert}.
 */
export function collectLetters(words: Iterable<string>): string[] {
  const letters = new Map<string, number>();
  const marks = new Map<string, Map<string, number>>();

  for (const word of words) {
    if (!SUPPORTED_LETTER.test(word)) continue;
    const clusters = new Set(word.toLowerCase().normalize('NFD').match(CLUSTER));
    const lettersInWord = new Set<string>();
    const markedInWord = new Set<string>();
    for (const cluster of clusters) {
      const letter = String.fromCodePoint(cluster.codePointAt(0)!);
      if (isOnKeyboard(cluster.normalize('NFC'))) continue;
      if (!isOnKeyboard(letter) && (SUPPORTED_LETTER.test(letter) || SHARED_LETTER.test(letter)))
        lettersInWord.add(letter);
      if (!LATIN_OR_CYRILLIC.test(letter)) continue;
      for (const char of cluster) if (MARK.test(char)) markedInWord.add(letter + char);
    }
    for (const letter of lettersInWord) increment(letters, letter);
    for (const marked of markedInWord) {
      const mark = String.fromCodePoint(marked.codePointAt(marked.length - 1)!);
      if (!marks.has(mark)) marks.set(mark, new Map());
      increment(marks.get(mark)!, marked);
    }
  }

  const found = [...letters].filter(([, count]) => count >= MIN_WORDS);
  for (const [mark, onLetters] of marks) {
    const common = [...onLetters].filter(([, count]) => count >= MIN_WORDS);
    if (common.length <= MAX_LETTERS_PER_MARK) found.push(...common);
    else found.push([MARK_BASE + mark, common.reduce((sum, [, count]) => sum + count, 0)]);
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

/** Which of these letters the text contains, whichever way it is composed. */
export function lettersIn(text: string, letters: string[]): string[] {
  const decomposed = text.toLowerCase().normalize('NFD');
  return letters.filter((letter) => decomposed.includes(textToInsert(letter).normalize('NFD')));
}
