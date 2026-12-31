/* eslint-disable svelte/prefer-svelte-reactivity -- the sets and maps here are bookkeeping, nothing on the screen reads them */
import {SvelteMap} from 'svelte/reactivity';
import type {IEntry, IMiniLcmJsInvokable, ReviewState} from '$lib/dotnet-types';

/** Whether the words on the rows of the list are reviewed. The rows never wait for it. */
export class ReviewSigns {
  readonly #states = new SvelteMap<string, ReviewState>();
  /** By the entries of one answer of the list: new entries come after every change, and then all rows are asked for again */
  readonly #asked = new WeakMap<ReadonlyMap<number, IEntry>, Set<string>>();
  #numbers = 0;
  readonly #askedLast = new Map<string, number>();

  of(entryId: string): ReviewState | undefined {
    return this.#states.get(entryId);
  }

  async load(api: Pick<IMiniLcmJsInvokable, 'getEntryReviews'>, entries: ReadonlyMap<number, IEntry>): Promise<void> {
    const asked = this.#asked.get(entries) ?? new Set();
    this.#asked.set(entries, asked);
    const ids = [...entries.values()].map(entry => entry.id).filter(id => !asked.has(id));
    if (!ids.length) return;
    const number = ++this.#numbers;
    ids.forEach(id => {
      asked.add(id);
      this.#askedLast.set(id, number);
    });
    try {
      const reviews = await api.getEntryReviews(ids);
      for (const {entryId, state} of reviews) {
        // A newer question can have been answered first
        if (this.#askedLast.get(entryId) === number) this.#states.set(entryId, state);
      }
    } catch (error) {
      // The words themselves are there, only the signs are missing
      console.error('Failed to load which words are reviewed', error);
    }
  }
}
