/* eslint-disable svelte/prefer-svelte-reactivity -- the plain Maps are lookups; only #byDomain is shown */
import {SortField, type IEntry, type IMiniLcmJsInvokable, type ISense} from '$lib/dotnet-types';
import {createEntryOptions} from '$lib/create-entry-options';
import {normalizeForExactCompare} from '$lib/entry-editor/duplicate-check/duplicate-check';
import type {WritingSystemService} from '$project/data';
import {defaultEntry, defaultSense} from '$lib/utils';
import {SvelteMap} from 'svelte/reactivity';
import type {Domain} from './domain-tree';

export interface CollectedWord {
  entryId: string;
  senseId: string;
  word: string;
  gloss: string;
  /** Set for words of this visit: `new` made the entry, `linked` only added the domain. */
  own?: 'new' | 'linked';
  state?: 'saving' | 'failed';
}

export type AddResult =
  | {kind: 'added' | 'linked' | 'already', word: CollectedWord}
  /** The word exists with another meaning, or without a gloss to compare. */
  | {kind: 'ask', existing: CollectedWord[]};

const PAGE_SIZE = 1000;

/**
 * Experiment: keeps the words of all domains on the device. Good enough to try the screens; a real version
 * needs one query for the counts and one for the words of a domain (see the experiment's doc for timings).
 */
export class WordCollection {
  readonly #api: IMiniLcmJsInvokable;
  readonly #writingSystems: WritingSystemService;
  readonly #entries = new Map<string, IEntry>();
  readonly #senses = new Map<string, CollectedWord[]>(); // by normalized word
  readonly #byDomain = new SvelteMap<string, CollectedWord[]>();
  #queue: Promise<unknown> = Promise.resolve();
  loading = $state(true);

  constructor(api: IMiniLcmJsInvokable, writingSystems: WritingSystemService) {
    this.#api = api;
    this.#writingSystems = writingSystems;
  }

  get wordWs() { return this.#writingSystems.vernacularNoAudio[0]; }
  get glossWs() { return this.#writingSystems.analysisNoAudio[0]; }

  async load(): Promise<void> {
    for (let offset = 0; ; offset += PAGE_SIZE) {
      const page = await this.#api.getEntries({
        offset, count: PAGE_SIZE, order: {field: SortField.Headword, writingSystem: 'default', ascending: true},
      });
      const words = new Map<string, CollectedWord[]>();
      for (const entry of page) this.#index(entry, words);
      for (const [domainId, list] of words) this.#byDomain.set(domainId, [...this.words(domainId), ...list]);
      if (page.length < PAGE_SIZE) break;
    }
    this.loading = false;
  }

  #index(entry: IEntry, byDomain: Map<string, CollectedWord[]>) {
    if (this.#entries.has(entry.id)) return;
    this.#entries.set(entry.id, entry);
    for (const sense of entry.senses) {
      const word = {
        entryId: entry.id,
        senseId: sense.id,
        word: this.#writingSystems.headword(entry, this.wordWs.wsId) || entry.lexemeForm[this.wordWs.wsId] || '',
        gloss: this.#writingSystems.pickBestAlternative(sense.gloss, 'analysis'),
      };
      this.#remember(word);
      for (const domain of sense.semanticDomains ?? []) {
        byDomain.set(domain.id, [...byDomain.get(domain.id) ?? [], word]);
      }
    }
  }

  #remember(word: CollectedWord) {
    const key = normalizeForExactCompare(word.word);
    this.#senses.set(key, [...this.#senses.get(key) ?? [], word]);
  }

  words(domainId: string): CollectedWord[] {
    return this.#byDomain.get(domainId) ?? [];
  }

  hasWords = (domainId: string): boolean => this.words(domainId).length > 0;

  existing(text: string): CollectedWord[] {
    return this.#senses.get(normalizeForExactCompare(text)) ?? [];
  }

  add(domain: Domain, text: string, gloss: string, evenIfExists = false): AddResult {
    const existing = this.#senses.get(normalizeForExactCompare(text)) ?? [];
    const here = this.words(domain.id);
    const sameMeaning = (word: CollectedWord) => normalizeForExactCompare(word.gloss) === normalizeForExactCompare(gloss);
    const isHere = (word: CollectedWord) => here.some(other => other.senseId === word.senseId);

    const already = existing.find(word => isHere(word) && (!gloss || sameMeaning(word)));
    if (already && !evenIfExists) return {kind: 'already', word: already};
    const same = gloss ? existing.find(sameMeaning) : undefined;
    if (same && !evenIfExists) return {kind: 'linked', word: this.link(domain, same)};
    if (existing.length && !evenIfExists) return {kind: 'ask', existing};

    const entry = defaultEntry();
    entry.lexemeForm[this.wordWs.wsId] = text;
    const sense = defaultSense(entry.id);
    if (gloss) sense.gloss[this.glossWs.wsId] = gloss;
    sense.semanticDomains = [$state.snapshot(domain) as Domain as ISense['semanticDomains'][number]];
    entry.senses = [sense];
    this.#entries.set(entry.id, entry);
    const word: CollectedWord = {entryId: entry.id, senseId: sense.id, word: text, gloss, own: 'new'};
    this.#remember(word);
    this.#set(domain.id, [word, ...here]);
    this.#save(domain.id, word, () => this.#api.createEntry(entry, createEntryOptions.withMainPublication));
    return {kind: 'added', word};
  }

  /** Adds the domain to a meaning that exists. */
  link(domain: Domain, existing: CollectedWord): CollectedWord {
    const word: CollectedWord = {...existing, own: 'linked', state: undefined};
    this.#set(domain.id, [word, ...this.words(domain.id)]);
    this.#save(domain.id, word, () => this.#updateSense(word, sense => {
      sense.semanticDomains = [...sense.semanticDomains, $state.snapshot(domain) as Domain as ISense['semanticDomains'][number]];
    }));
    return word;
  }

  setGloss(domainId: string, word: CollectedWord, gloss: string) {
    this.#patch(domainId, word.senseId, {gloss});
    const known = this.#senses.get(normalizeForExactCompare(word.word))?.find(other => other.senseId === word.senseId);
    if (known) known.gloss = gloss;
    this.#save(domainId, word, () => this.#updateSense(word, sense => { sense.gloss[this.glossWs.wsId] = gloss; }));
  }

  /** Takes back only what this visit added. Returns how to undo that. */
  remove(domain: Domain, word: CollectedWord): () => void {
    this.#set(domain.id, this.words(domain.id).filter(other => other.senseId !== word.senseId));
    if (word.own === 'linked') {
      this.#save(domain.id, word, () => this.#updateSense(word, sense => {
        sense.semanticDomains = sense.semanticDomains.filter(other => other.id !== domain.id);
      }));
      return () => void this.link(domain, word);
    }
    const key = normalizeForExactCompare(word.word);
    this.#senses.set(key, (this.#senses.get(key) ?? []).filter(other => other.senseId !== word.senseId));
    this.#save(domain.id, word, () => this.#api.deleteEntry(word.entryId));
    return () => void this.add(domain, word.word, word.gloss, true);
  }

  retry(domainId: string, word: CollectedWord) {
    const action = this.#failed.get(word.senseId);
    if (action) this.#save(domainId, word, action);
  }

  async #updateSense(word: CollectedWord, change: (sense: ISense) => void): Promise<void> {
    const before = await this.#api.getEntry(word.entryId);
    if (!before) throw new Error('The word was deleted');
    const after = JSON.parse(JSON.stringify(before)) as IEntry;
    const sense = after.senses.find(sense => sense.id === word.senseId);
    if (!sense) throw new Error('The meaning was deleted');
    change(sense);
    await this.#api.updateEntry(before, after);
  }

  readonly #failed = new Map<string, () => Promise<unknown>>();
  // One after the other, so a gloss never overtakes the word it belongs to.
  #save(domainId: string, word: CollectedWord, action: () => Promise<unknown>) {
    this.#patch(domainId, word.senseId, {state: 'saving'});
    this.#queue = this.#queue.then(async () => {
      try {
        await action();
        this.#failed.delete(word.senseId);
        this.#patch(domainId, word.senseId, {state: undefined});
      } catch (error) {
        console.error(error);
        this.#failed.set(word.senseId, action);
        this.#patch(domainId, word.senseId, {state: 'failed'});
      }
    });
  }

  #set(domainId: string, words: CollectedWord[]) {
    this.#byDomain.set(domainId, words);
  }

  #patch(domainId: string, senseId: string, change: Partial<CollectedWord>) {
    this.#set(domainId, this.words(domainId).map(word => word.senseId === senseId ? {...word, ...change} : word));
  }
}
