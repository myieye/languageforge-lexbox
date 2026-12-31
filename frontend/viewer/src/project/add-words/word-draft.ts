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
  /** Set when it is stored. Without one it may be anybody's. */
  user?: string;
}

export const EMPTY_DRAFT: Draft = {word: '', gloss: ''};
const NAME = 'add-words-draft';

function keyOf(session: string, place: string): string {
  return `${NAME}:${session}:${place}`;
}

/** A project is its type and code, with which each place begins. */
function draftsOf(project: string): string[] {
  try {
    return Object.keys(localStorage).filter(key => key.startsWith(`${NAME}:`) && key.split(':').slice(2, 4).join(':') === project);
  } catch (error) {
    logError(error);
    return [];
  }
}

/** Whether something in them is only there. A word that was entered is in the store or the project. */
export function hasWordDrafts(project: string): boolean {
  return draftsOf(project).map(read).some(({word, gloss, added}) => !!gloss || !!word && word !== (added?.marked ?? added?.word));
}

export function forgetWordDrafts(project: string): void {
  draftsOf(project).forEach(key => localStorage.removeItem(key));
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

export function storeDraft({session, user}: AddedWords, place: string, draft: Draft): void {
  try {
    if (draft.word || draft.gloss) localStorage.setItem(keyOf(session, place), JSON.stringify({...draft, user}));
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
    if (draft.user && draft.user !== words.user) return;
    use(draft); // before the old one is gone
    localStorage.removeItem(key);
  })));
}
