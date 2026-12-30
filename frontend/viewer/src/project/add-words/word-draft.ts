import {logError} from '$lib/errors/global-errors';
import type {AddedWords} from './added-words.svelte';
import type {StoredWord} from './word-store';

/**
 * Half-typed text. Like a word that isn't saved yet, it belongs to the window it was typed in, and survives closing the
 * app: it is stored with the session of that window, and another one gets it only after that session has ended.
 */
export interface Draft {
  word: string;
  gloss: string;
  /** The word is saved already, and its meaning isn't */
  added?: StoredWord;
}

export const EMPTY_DRAFT: Draft = {word: '', gloss: ''};
const NAME = 'add-words-draft';

function keyOf(session: string, place: string): string {
  return `${NAME}:${session}:${place}`;
}

function read(key: string): Draft {
  try {
    return {...EMPTY_DRAFT, ...JSON.parse(localStorage.getItem(key) ?? '{}') as Partial<Draft>};
  } catch (error) {
    logError(error);
    return EMPTY_DRAFT;
  }
}

/** The place is the project, or one meaning of a word list in it */
export function readDraft({session}: AddedWords, place: string): Draft {
  return read(keyOf(session, place));
}

export function storeDraft({session}: AddedWords, place: string, draft: Draft): void {
  try {
    if (draft.word || draft.gloss) localStorage.setItem(keyOf(session, place), JSON.stringify(draft));
    else localStorage.removeItem(keyOf(session, place));
  } catch (error) {
    logError(error); // full or blocked: it can still be added
  }
}

/** Moves the text of a closed window here. If there are several, the others wait for the next time. */
export async function takeOverDraft(words: AddedWords, place: string, isFree: () => boolean, use: (draft: Draft) => void): Promise<void> {
  const sessions = Object.keys(localStorage).map(key => key.split(':'))
    .filter(([name, session, ...rest]) => name === NAME && session !== words.session && rest.join(':') === place)
    .map(([, session]) => session);
  await Promise.all(sessions.map(session => words.whenEnded(session, () => {
    const key = keyOf(session, place);
    if (!isFree() || !localStorage.getItem(key)) return;
    const draft = read(key);
    use(draft); // before the old one is gone
    localStorage.removeItem(key);
  })));
}
