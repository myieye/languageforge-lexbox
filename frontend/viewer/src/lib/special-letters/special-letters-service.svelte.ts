import {WritingSystemType, type IWordLetters, type IWritingSystem} from '$lib/dotnet-types';
import type {ReadonlyDeep} from 'type-fest';
import {type ProjectStorage, useProjectStorage} from '$lib/storage';
import {type ProjectContext, useProjectContext} from '$project/project-context.svelte';
import {lettersAdded, pickSpecialLetters} from './collect-letters';

/** Marks a field that offers special letters. Its value is the writing system, or ALL_VERNACULAR. */
export const LETTERS_ATTRIBUTE = 'data-letters-ws';
export const ALL_VERNACULAR = '*';

export function lettersAttribute(ws: ReadonlyDeep<IWritingSystem>, readonly: boolean): Record<string, string> {
  return ws.type === WritingSystemType.Vernacular && !ws.isAudio && !readonly ? {[LETTERS_ATTRIBUTE]: ws.wsId} : {};
}

const HARDLY_ANY_WORDS = 10;
/** Only in a small project do a few new words change its letters. */
const SMALL_PROJECT = 500;
const REFRESH_AFTER_MS = 60_000;
/** How often someone must type special letters without the buttons before the row goes away. */
const TIMES_TYPED = 5;

const symbol = Symbol.for('fw-lite-special-letters');
export function useSpecialLetters(): SpecialLettersService {
  const projectContext = useProjectContext();
  const storage = useProjectStorage();
  return projectContext.getOrAdd(symbol, () => new SpecialLettersService(projectContext, storage));
}

export class SpecialLettersService {
  #letters = $state.raw<Record<string, string[]>>({});
  #loadedAt?: number;
  #loading?: Promise<void>;
  #isSmall = false;
  #typed = new Set<string>();
  #timesTyped = 0;
  #hasKeyboard = false;

  constructor(
    private projectContext: ProjectContext,
    private storage: ProjectStorage,
  ) {}

  get shown(): boolean {
    return !this.storage.specialLetters.loading && this.storage.specialLetters.current !== 'hide';
  }

  setShown(shown: boolean): void {
    void this.storage.specialLetters.set(shown ? 'show' : 'hide');
  }

  /** A writing system with hardly any words gets the letters of the others. */
  lettersFor(wsId: string): string[] {
    return this.#letters[wsId] ?? this.#letters[ALL_VERNACULAR] ?? [];
  }

  /** Never throws: typing must not depend on this. */
  async load(): Promise<void> {
    const isStale = this.#isSmall && Date.now() - (this.#loadedAt ?? 0) > REFRESH_AFTER_MS;
    if (this.#loadedAt && !isStale) return;
    this.#loading ??= this.#load().finally(() => (this.#loading = undefined));
    await this.#loading;
  }

  async #load(): Promise<void> {
    const api = this.projectContext.maybeApi;
    if (!api) return;
    try {
      this.#setLetters(await api.getWordLetters());
    } catch (error) {
      console.warn('Could not work out the special letters', error);
    }
    this.#loadedAt = Date.now();
  }

  #setLetters(used: IWordLetters[]): void {
    this.#isSmall = used.reduce((sum, ws) => sum + ws.wordCount, 0) < SMALL_PROJECT;
    const known = used.filter((ws) => ws.wordCount >= HARDLY_ANY_WORDS).map((ws) => [ws.wsId, ws.letters] as const);
    const all = [ALL_VERNACULAR, used.flatMap((ws) => ws.letters)] as const;
    this.#letters = Object.fromEntries([...known, all].map(([wsId, letters]) => [wsId, pickSpecialLetters(letters)]));
  }

  /** The user has shown or hidden the row, or used it. */
  get #isDecided(): boolean {
    return !!this.storage.specialLetters.current;
  }

  onButtonUsed(): void {
    if (!this.#isDecided) this.setShown(true);
  }

  /**
   * Someone who types these letters without the buttons has a keyboard for them, and doesn't need the row.
   * Until they move to another field it stays, so that nothing moves while they type: see {@link hideIfNotNeeded}.
   */
  onTyped(wsId: string, before: string, after: string): void {
    const letters = this.lettersFor(wsId);
    const added = lettersAdded(before, after, letters);
    if (!added.length) return;
    this.#timesTyped++;
    added.forEach((letter) => this.#typed.add(letter));
    const typed = letters.filter((letter) => this.#typed.has(letter));
    this.#hasKeyboard = this.#timesTyped >= TIMES_TYPED && typed.length >= letters.length / 2;
  }

  hideIfNotNeeded(): void {
    if (this.#hasKeyboard && !this.#isDecided) this.setShown(false);
  }
}
