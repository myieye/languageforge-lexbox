/* eslint-disable svelte/prefer-svelte-reactivity -- replaced as a whole */
import type {IEntryOutline, IMiniLcmJsInvokable} from '$lib/dotnet-types';
import {normalizeForExactCompare} from '$lib/entry-editor/duplicate-check/duplicate-check';
import {logError} from '$lib/errors/global-errors';
import {unlessConnectionLost} from '$lib/services/backend-connection';
import {useEventBus} from '$lib/services/event-bus';
import {useProjectStorage} from '$lib/storage';
import type {StoredWordList, WordListContent} from '$lib/storage/stored-word-list';
import {readEntryOutlines} from '$project/data/entry-outlines';
import {useProjectContext} from '$project/project-context.svelte';
import {useAddedWords, type AddedWord, type AddedWords} from './added-words.svelte';

type Api = Pick<IMiniLcmJsInvokable, 'countEntries' | 'getEntryOutlines' | 'getEntriesByIds'>;

const symbol = Symbol.for('fw-lite-word-list');

export function useWordList(): WordList {
  const project = useProjectContext();
  const words = useAddedWords();
  const storage = useProjectStorage();
  const eventBus = useEventBus();
  return project.getOrAdd(symbol, () => {
    const list = new WordList(() => project.api, () => words.current, storage.wordListFor(project.projectType));
    $effect(() => eventBus.onProjectEntriesChanged(project.projectCode,
      ({changedEntryIds, deletedEntryIds}) => list.entriesChanged([...changedEntryIds, ...deletedEntryIds])));
    return list;
  });
}

/** Written or recorded */
function hasForm({lexemeForm, citationForm}: Pick<IEntryOutline, 'lexemeForm' | 'citationForm'>): boolean {
  return [lexemeForm, citationForm].some(form => Object.values(form).some(text => text?.trim()));
}

/** With more changes than this at once, reading everything again is quicker */
const MAX_SINGLE_UPDATES = 500;

/**
 * Goes through a list of meanings. Which of them have a word isn't stored: the dictionary says it, so a list can be
 * loaded again anywhere, and words of other people count too.
 */
export class WordList {
  prompts = $state.raw<string[]>([]);
  language = $state<string>();
  /** As many as there are prompts when the end is reached */
  index = $state(0);
  open = $state(false);
  loaded = $state(false);
  /** The dictionary's words for the prompts, by id */
  #known = $state.raw(new Map<string, IEntryOutline>());
  /** All of them were read */
  #complete = false;
  #changedIds = new Set<string>();
  /** For a moment two, when the page starts again for another user */
  #visits = 0;
  #reading?: Promise<void>;
  #loading?: Promise<void>;

  constructor(
    private readonly api: () => Api,
    private readonly currentWords: () => AddedWords,
    private readonly storage: StoredWordList,
  ) {}

  get words(): AddedWords {
    return this.currentWords();
  }

  readonly atEnd = $derived(this.index >= this.prompts.length);
  readonly #exact = $derived(new Set(this.prompts.map(normalizeForExactCompare)));
  readonly #byLowerCase = $derived.by(() => {
    const result = new Map<string, string[]>();
    for (const meaning of this.#exact) result.set(meaning.toLowerCase(), [...result.get(meaning.toLowerCase()) ?? [], meaning]);
    return result;
  });

  /** A word that was taken off the list is still in the dictionary for a while */
  readonly #byMeaning = $derived.by(() => {
    // One that was typed without the list, and so without a language for its meaning, is like any other in the dictionary
    const here = new Set([...this.words.words.filter(({data}) => data.glossLanguage), this.words.removed].map(word => word?.id));
    const result = new Map<string, IEntryOutline[]>();
    for (const outline of this.#known.values()) {
      if (here.has(outline.id)) continue;
      for (const key of new Set(this.#meanings(outline))) result.set(key, [...result.get(key) ?? [], outline]);
    }
    return result;
  });

  /** Of these, a meaning with only a photo still lacks its word */
  readonly #answered = $derived.by(() => new Set([
    ...this.words.words.filter(({data, gloss, word, soundUrl}) => gloss && data.glossLanguage === this.language && (word || soundUrl))
      .flatMap(({gloss}) => this.#promptsFor(gloss)),
    ...[...this.#byMeaning].filter(([, outlines]) => outlines.some(hasForm)).map(([key]) => key),
  ]));

  /** The words for the current prompt that weren't added in this visit */
  readonly existing = $derived(this.open && !this.atEnd ? this.#byMeaning.get(normalizeForExactCompare(this.prompts[this.index])) ?? [] : []);
  readonly answered = $derived(!this.atEnd && this.#isAnswered(this.prompts[this.index]));

  get unanswered(): number {
    return this.prompts.filter(prompt => !this.#isAnswered(prompt)).length;
  }

  #isAnswered(prompt: string): boolean {
    return this.#answered.has(normalizeForExactCompare(prompt));
  }

  /** Upper and lower case count only where the list itself has both, such as German "Arm" and "arm" */
  #promptsFor(meaning: string | undefined): string[] {
    const exact = normalizeForExactCompare(meaning);
    return this.#exact.has(exact) ? [exact] : this.#byLowerCase.get(exact.toLowerCase()) ?? [];
  }

  #meanings({senses}: Pick<IEntryOutline, 'senses'>): string[] {
    return senses.flatMap(({gloss}) => this.#promptsFor(gloss[this.language!]));
  }

  /** Call when the page opens. It shows where the person was, whether that has a word by now or not. */
  async visit(): Promise<void> {
    this.#visits++;
    this.#loading ??= this.#load();
    await this.#loading;
    if (this.open) this.#show();
    await this.#read();
  }

  async #load(): Promise<void> {
    try {
      const stored = await this.storage.load();
      if (stored && !this.prompts.length) Object.assign(this, stored, {index: Math.min(stored.index, stored.prompts.length)});
    } catch (error) {
      logError(error);
      this.#loading = undefined; // the next visit tries again
    } finally {
      this.loaded = true;
    }
  }

  /** Call when the page closes. Changes are then only noted, and read when it opens again. */
  leave(): void {
    this.#visits--;
  }

  async replace(content: WordListContent): Promise<void> {
    await this.storage.replace(content);
    this.#known = new Map();
    this.#complete = false;
    Object.assign(this, {...content, open: true});
    this.#go(0); // what is added while the dictionary is read belongs to the new list
    const shown = this.words.prompt;
    await this.#read();
    if (this.words.prompt === shown && !this.words.current) this.startAgain();
  }

  /** At the first one without a word */
  startAgain(): void {
    this.#go(this.#nextAfter(-1));
  }

  next(): void {
    // Before the dictionary is read, nothing says what to pass over
    if (!this.#complete) void this.#read(); // it failed, or isn't done
    this.#go(this.#complete ? this.#nextAfter(this.index) : this.index + 1);
  }

  back(): void {
    if (this.index) this.#go(this.index - 1);
  }

  close(): void {
    this.open = false;
    this.#show();
    this.#storePlace();
  }

  resume(): void {
    this.open = true;
    this.#go(this.index);
    void this.#read();
  }

  #nextAfter(index: number): number {
    const next = this.prompts.findIndex((prompt, i) => i > index && !this.#isAnswered(prompt));
    return next < 0 ? this.prompts.length : next;
  }

  #go(index: number): void {
    this.index = index;
    this.#show();
    this.#storePlace();
  }

  #show(): void {
    this.words.ask(this.open && !this.atEnd ? {gloss: this.prompts[this.index], language: this.language!} : undefined);
  }

  #storePlace(): void {
    this.storage.setPlace({index: this.index, open: this.open}).catch(logError);
  }

  /** The word belongs to the current prompt, or needs attention */
  shows(word: AddedWord): boolean {
    return !this.open || word.status === 'failed' || !this.atEnd && this.words.answers(word);
  }

  entriesChanged(ids: string[]): void {
    if (!this.#complete && !this.#reading) return;
    ids.forEach(id => this.#changedIds.add(id));
    void this.#read();
  }

  /** One at a time. What changes meanwhile is read right after. */
  #read(): Promise<void> {
    if (!this.open || !this.#visits || !this.language) return Promise.resolve();
    if (this.#reading) return this.#reading;
    if (this.#complete && !this.#changedIds.size) return Promise.resolve(); // or it would end before it is assigned
    return this.#reading = (async () => {
      try {
        while (!this.#complete || this.#changedIds.size) {
          const ids = [...this.#changedIds];
          this.#changedIds.clear();
          if (this.#complete && ids.length <= MAX_SINGLE_UPDATES) {
            const known = new Map(this.#known);
            ids.forEach(id => known.delete(id));
            this.#remember(known, await unlessConnectionLost(() => this.api().getEntriesByIds(ids)));
          } else {
            this.#complete = false;
            const outlines = await unlessConnectionLost(() => readEntryOutlines(this.api()));
            this.#complete = true;
            this.#remember(new Map(), outlines.values());
          }
        }
      } catch (error) {
        this.#complete = false; // the list goes on without it, and it is read at the next chance
        logError(error);
      } finally {
        this.#reading = undefined;
      }
    })();
  }

  #remember(known: Map<string, IEntryOutline>, outlines: Iterable<IEntryOutline>): void {
    for (const outline of outlines) if (this.#meanings(outline).length) known.set(outline.id, outline);
    this.#known = known;
  }
}
