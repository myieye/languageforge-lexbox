import {SvelteMap} from 'svelte/reactivity';
import {watch} from 'runed';

import type {IMiniLcmJsInvokable} from '$lib/dotnet-types';
import type {IReversalIndexRow} from '$lib/dotnet-types/generated-types/MiniLcm/Models/IReversalIndexRow';

export interface ReversalQuery {
  /** Of the index. Undefined until it is known, and nothing loads before that. */
  writingSystem: string | undefined;
  search: string;
  matchDiacritics: boolean;
}

/** One search of one index. The ids never change, so rows that load later can't overlap or skip any. */
export interface ReversalResults {
  readonly query: ReversalQuery;
  readonly ids: readonly string[];
  /** The rows loaded so far, by id. Null for an entry that is gone by now. */
  readonly rows: ReadonlyMap<string, IReversalIndexRow | null>;
}

interface LoadedResults extends ReversalResults {
  readonly rows: SvelteMap<string, IReversalIndexRow | null>;
  readonly batches: SvelteMap<number, Promise<void>>;
}

type ReversalApi = Pick<IMiniLcmJsInvokable, 'findReversalEntries' | 'getReversalIndexRows'>;

const SEARCH_DEBOUNCE_MS = 150;
const DATA_CHANGE_DEBOUNCE_MS = 600;

/** Loads a reversal index: the order of all its entries at once, and their content as the list scrolls. */
export class ReversalLoader {
  #results = $state.raw<LoadedResults>();
  #error = $state.raw<Error>();
  #timer?: ReturnType<typeof setTimeout>;
  #latest = 0;
  #changedWhileLoading = false;
  #destroyed = false;

  readonly #queryKey = $derived.by(() => JSON.stringify(this.query()));
  /** True until `results` are those of the current query */
  readonly loading = $derived(this.#queryKey !== (this.#results && JSON.stringify(this.#results.query)));

  constructor(
    private readonly api: ReversalApi,
    private readonly query: () => ReversalQuery,
    /** The first and last row index on screen */
    private readonly renderedRows: () => [first: number, last: number],
    private readonly batchSize = 50,
  ) {
    // Created in a $derived, this watch lives as long as the component
    watch(() => this.#queryKey, () => {
      if (this.#destroyed) return;
      this.#error = undefined;
      const query = this.query();
      // typing waits for the next key; the first load and another language don't
      this.#refreshAfter(query.writingSystem === this.#results?.query.writingSystem ? SEARCH_DEBOUNCE_MS : 0);
    });
  }

  /** Stays the previous results until those of a new query are there */
  get results(): ReversalResults | undefined {
    return this.#results;
  }

  /** Of the last search or batch, until the query changes or a refresh succeeds */
  get error(): Error | undefined {
    return this.#error;
  }

  destroy(): void {
    this.#destroyed = true;
    clearTimeout(this.#timer);
    this.#latest++;
  }

  /** Call when the data may have changed. The list keeps its place. */
  refreshSoon(): void {
    // Restarting a running search would only delay it, so it runs again afterwards
    if (this.loading) this.#changedWhileLoading = true;
    else this.#refreshAfter(DATA_CHANGE_DEBOUNCE_MS);
  }

  retry(): Promise<void> {
    clearTimeout(this.#timer);
    return this.#refresh();
  }

  async loadRow(index: number): Promise<void> {
    const results = this.#results;
    if (!results) return;
    try {
      await this.#loadBatch(results, Math.floor(index / this.batchSize));
    } catch (e) {
      if (results === this.#results) this.#error = toError(e);
    }
  }

  #refreshAfter(ms: number): void {
    clearTimeout(this.#timer);
    this.#timer = setTimeout(() => void this.#refresh(), ms);
  }

  async #refresh(): Promise<void> {
    const current = ++this.#latest;
    const query = this.query();
    const {writingSystem} = query;
    if (!writingSystem) return;
    try {
      const ids = await this.api.findReversalEntries(writingSystem, query.search, query.matchDiacritics);
      if (current !== this.#latest) return;
      const [first, last] = this.loading ? [0, 0] : this.renderedRows();
      const results: LoadedResults = {query, ids, rows: new SvelteMap(), batches: new SvelteMap()};
      const lastBatch = Math.floor(Math.min(last, Math.max(0, ids.length - 1)) / this.batchSize);
      for (let batch = Math.min(lastBatch, Math.floor(first / this.batchSize)); batch <= lastBatch; batch++) await this.#loadBatch(results, batch);
      if (current !== this.#latest) return;
      this.#results = results;
      this.#error = undefined;
      if (this.#changedWhileLoading) {
        this.#changedWhileLoading = false;
        this.#refreshAfter(DATA_CHANGE_DEBOUNCE_MS);
      }
    } catch (e) {
      if (current === this.#latest) this.#error = toError(e);
    }
  }

  #loadBatch(results: LoadedResults, batch: number): Promise<void> {
    const running = results.batches.get(batch);
    if (running) return running;
    const load = this.#fetchBatch(results, batch).catch((e: unknown) => {
      results.batches.delete(batch);
      throw e;
    });
    results.batches.set(batch, load);
    return load;
  }

  async #fetchBatch(results: LoadedResults, batch: number): Promise<void> {
    const ids = results.ids.slice(batch * this.batchSize, (batch + 1) * this.batchSize);
    if (!ids.length) return;
    const rows = await this.api.getReversalIndexRows(results.query.writingSystem!, ids);
    for (const id of ids) results.rows.set(id, rows.find(row => row.id === id) ?? null);
  }
}

function toError(e: unknown): Error {
  return e instanceof Error ? e : new Error(String(e));
}
