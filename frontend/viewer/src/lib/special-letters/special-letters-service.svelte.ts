import {SortField} from '$lib/dotnet-types/generated-types/MiniLcm/SortField';
import {WritingSystemType, type IEntry, type IMiniLcmJsInvokable, type IWritingSystem} from '$lib/dotnet-types';
import type {ReadonlyDeep} from 'type-fest';
import {type ProjectStorage, useProjectStorage} from '$lib/storage';
import {type ProjectContext, useProjectContext} from '$project/project-context.svelte';
import {collectLetters, lettersIn} from './collect-letters';

/** Marks a field that offers special letters. Its value is the writing system, or ALL_VERNACULAR. */
export const LETTERS_ATTRIBUTE = 'data-letters-ws';
export const ALL_VERNACULAR = '*';

export function lettersAttribute(ws: ReadonlyDeep<IWritingSystem>, readonly: boolean): Record<string, string> {
  return ws.type === WritingSystemType.Vernacular && !ws.isAudio && !readonly ? {[LETTERS_ATTRIBUTE]: ws.wsId} : {};
}

const READ_WHOLE_BELOW = 2000;
const SAMPLE_PAGES = 5;
const SAMPLE_PAGE_SIZE = 200;
const SMALL_PROJECT = 500;
const HARDLY_ANY_WORDS = 10;
const REFRESH_AFTER_MS = 60_000;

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
  #typedOnKeyboard: Record<string, string[]> = {};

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

  /** Call when a field gets focus. Never throws: typing must not depend on this. */
  async load(): Promise<void> {
    if (!this.shown) return;
    const isStale = this.#isSmall && Date.now() - (this.#loadedAt ?? 0) > REFRESH_AFTER_MS;
    if (this.#loadedAt && !isStale) return;
    this.#loading ??= this.#load().finally(() => (this.#loading = undefined));
    await this.#loading;
  }

  async #load(): Promise<void> {
    const api = this.projectContext.maybeApi;
    if (!api) return;
    try {
      const words = await sampleWords(api);
      this.#isSmall = words.entryCount < SMALL_PROJECT;
      const known = Object.entries(words.byWs).filter(
        ([wsId, forms]) => wsId === ALL_VERNACULAR || forms.length >= HARDLY_ANY_WORDS,
      );
      this.#letters = Object.fromEntries(known.map(([wsId, forms]) => [wsId, collectLetters(forms)]));
    } catch (error) {
      console.warn('Could not work out the special letters', error);
    }
    this.#loadedAt = Date.now();
  }

  /** Someone who types these letters without the buttons has a keyboard for them, so the row goes away by itself. */
  onTyped(wsId: string, text: string): void {
    const letters = this.lettersFor(wsId);
    const typed = (this.#typedOnKeyboard[wsId] ??= []);
    typed.push(...lettersIn(text, letters).filter((letter) => !typed.includes(letter)));
    const hasKeyboard = letters.length > 0 && typed.length >= letters.length / 2;
    if (hasKeyboard && !this.storage.specialLetters.current) this.setShown(false);
  }
}

/**
 * Every page costs a sort of the whole project, so a large one is only sampled.
 * TODO before this ships: a backend query for the forms alone reads 50,000 words in about 0.1 s.
 */
async function sampleWords(api: IMiniLcmJsInvokable): Promise<{entryCount: number; byWs: Record<string, string[]>}> {
  const entryCount = await api.countEntries(undefined, undefined);
  const isLarge = entryCount > READ_WHOLE_BELOW;
  const pages = isLarge ? SAMPLE_PAGES : 1;
  const count = isLarge ? SAMPLE_PAGE_SIZE : READ_WHOLE_BELOW;
  const byWs: Record<string, string[]> = {[ALL_VERNACULAR]: []};
  for (let page = 0; page < pages; page++) {
    const offset = Math.floor((page * entryCount) / pages);
    const order = {field: SortField.Headword, writingSystem: 'default', ascending: true};
    for (const entry of await api.getEntries({offset, count, order})) addForms(entry, byWs);
  }
  return {entryCount, byWs};
}

function addForms(entry: IEntry, byWs: Record<string, string[]>): void {
  const wsIds = new Set([...Object.keys(entry.lexemeForm), ...Object.keys(entry.citationForm)]);
  for (const wsId of wsIds) {
    if (wsId.toLowerCase().includes('-zxxx-')) continue; // audio
    const forms = `${entry.lexemeForm[wsId] ?? ''} ${entry.citationForm[wsId] ?? ''}`;
    (byWs[wsId] ??= []).push(forms);
    byWs[ALL_VERNACULAR].push(forms);
  }
}
