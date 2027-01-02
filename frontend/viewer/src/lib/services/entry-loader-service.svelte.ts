/**
 * EntryLoaderService - Loads the entries list for the current search, filter and sort.
 * @see {@link ./ENTRY_LOADER_SERVICE.md} for how the pieces fit together.
 */

import {SvelteMap} from 'svelte/reactivity';
import {watch} from 'runed';

import type {IEntry, IEntryLetter} from '$lib/dotnet-types';
import type {ExtraSearchFields} from '$lib/dotnet-types/generated-types/MiniLcm/ExtraSearchFields';
import type {IFilterQueryOptions} from '$lib/dotnet-types/generated-types/MiniLcm/IFilterQueryOptions';
import type {IMiniLcmJsInvokable} from '$lib/dotnet-types/generated-types/FwLiteShared/Services/IMiniLcmJsInvokable';
import type {IQueryOptions} from '$lib/dotnet-types/generated-types/MiniLcm/IQueryOptions';
import type {IGlossRowOptions} from '$lib/dotnet-types/generated-types/MiniLcm/IGlossRowOptions';
import {GLOSS_SORT, type SortConfig} from '$project/browse/sort/options';
import {parseRowId, rowIdOf} from '$project/browse/row-id';
import {SortField} from '$lib/dotnet-types/generated-types/MiniLcm/SortField';

export interface EntryQuery {
  search: string;
  sort: SortConfig | undefined;
  gridifyFilter: string | undefined;
  matchDiacritics: boolean;
  /** Only words that nobody reviewed, or that changed since */
  needsReview?: boolean;
  /** Left out, the search covers the core fields only. */
  searchFields?: ExtraSearchFields;
}

/** What one query returned: its count, plus the entries loaded so far by row index. In gloss order a row is one sense of its entry. */
export interface EntryResults {
  readonly query: EntryQuery;
  readonly count: number;
  /** In gloss order, the first row without a gloss, if there is one. */
  readonly noGlossFrom?: number;
  readonly entries: ReadonlyMap<number, IEntry>;
  /** See `rowIdOf`; `indexById` goes by it too. */
  readonly rowIds: ReadonlyMap<number, string>;
  readonly indexById: ReadonlyMap<string, number>;
  /** Grows with each refresh started, so a caller can tell whether these results include a change it saw. */
  readonly refreshId: number;
  /** Equal for results of the same search, filter and sort. */
  readonly queryKey: string;
}

interface LoadedResults extends EntryResults {
  readonly entries: SvelteMap<number, IEntry>;
  readonly rowIds: SvelteMap<number, string>;
  readonly indexById: SvelteMap<string, number>;
  readonly batchLoads: SvelteMap<number, Promise<void>>;
  readonly indexLookups: SvelteMap<string, Promise<number>>;
}

interface Row {
  id: string;
  entry: IEntry;
}

function filterOptions(query: EntryQuery): IFilterQueryOptions {
  return {
    filter: query.gridifyFilter ? {gridifyFilter: query.gridifyFilter} : undefined,
    matchDiacritics: query.matchDiacritics,
    searchFields: query.searchFields,
    needsReview: query.needsReview,
  };
}

function glossOptions(query: EntryQuery, offset: number, count: number): IGlossRowOptions | undefined {
  if (query.sort?.field !== GLOSS_SORT) return undefined;
  return {...filterOptions(query), writingSystem: query.sort.writingSystem ?? 'default', headwordWritingSystem: query.sort.headwordWs ?? 'default', offset, count};
}

/** How many rows a query has: entries, or in gloss order their senses. */
export async function countRows(api: IMiniLcmJsInvokable, query: EntryQuery, countLimit?: number): Promise<{count: number, noGlossFrom?: number}> {
  const search = query.search || undefined;
  const options = glossOptions(query, 0, 0);
  if (!options) return {count: await api.countEntries(search, {...filterOptions(query), countLimit})};
  const {count, withGloss} = await api.countGlossRows(search, {...options, countLimit});
  return {count, noGlossFrom: withGloss < count ? withGloss : undefined};
}

interface EntryLoaderOptions {
  query: () => EntryQuery;
  /** The first and last row index the list has on screen right now. */
  renderedRows: () => [first: number, last: number];
  /** Holds back the first load until the query has settled, so it isn't thrown away. */
  ready?: () => boolean;
}

// Short because the previous results stay visible until the new ones are ready, so extra queries don't flicker.
const QUERY_DEBOUNCE_MS = 150;
// 1-2 character searches skip full-text search and can take half a second on large projects, so wait for the next keystroke.
const SHORT_SEARCH_DEBOUNCE_MS = 400;
const DATA_CHANGE_DEBOUNCE_MS = 600;

function toError(e: unknown): Error {
  return e instanceof Error ? e : new Error(String(e));
}

export class EntryLoaderService {
  #results = $state.raw<LoadedResults>();
  #querying = $state(false);
  #error = $state.raw<Error>();

  readonly #queryKey = $derived.by(() => JSON.stringify(this.options.query()));
  /** True while `results` are not yet the results of the current search, filter and sort. */
  readonly loading = $derived(this.#queryKey !== this.#results?.queryKey);

  #refreshTimer?: ReturnType<typeof setTimeout>;
  #latestRefresh = 0;
  #dataChangedDuringQuery = false;
  #firstLoadStarted = false;
  #scheduledQueryKey: string | undefined;
  #destroyed = false;

  constructor(
    private readonly api: IMiniLcmJsInvokable,
    private readonly options: EntryLoaderOptions,
    private readonly batchSize = 50,
  ) {
    // Runs once for the first load, then whenever the search, filter or sort really changes.
    // Created in a $derived, this watch lives as long as the component, so it checks `#destroyed`.
    watch(() => [this.options.ready?.() ?? true, this.#queryKey] as const, ([ready, queryKey]) => {
      // ready() re-runs this whenever the writing systems are fetched again, which changes nothing
      if (!ready || this.#destroyed || queryKey === this.#scheduledQueryKey) return;
      this.#scheduledQueryKey = queryKey;
      // A failure belongs to the query that hit it, not to the one now loading.
      this.#error = undefined;
      this.#refreshAfter(this.#firstLoadStarted ? this.#queryDebounceMs() : 0);
      this.#firstLoadStarted = true;
    });
  }

  /** What the list shows. Undefined until the first load, then replaced as a whole each time a refresh finishes. */
  get results(): EntryResults | undefined {
    return this.#results;
  }

  /** True while a query for a changed search, filter or sort is running. */
  get querying(): boolean {
    return this.#querying;
  }

  /** The last failed query or batch load. Cleared when the query changes or a refresh succeeds. */
  get error(): Error | undefined {
    return this.#error;
  }

  /** The `refreshId` of the newest refresh started so far. */
  get latestRefreshId(): number {
    return this.#latestRefresh;
  }

  destroy(): void {
    this.#destroyed = true;
    clearTimeout(this.#refreshTimer);
    this.#latestRefresh++;
  }

  /** Call when the data may have changed. Refreshes the rows on screen without a loading state. */
  refreshSoon(): void {
    // The first load starts once the query is ready and picks the change up.
    if (!this.#firstLoadStarted || this.#destroyed) return;
    // A query change that is waiting to run will pick the change up, so don't push it back.
    if (this.#refreshTimer !== undefined && this.loading) return;
    // Restarting a running query would throw its work away, and steady changes could keep it from ever landing.
    if (this.querying) {
      this.#dataChangedDuringQuery = true;
      return;
    }
    this.#refreshAfter(DATA_CHANGE_DEBOUNCE_MS);
  }

  /** Refreshes now, after a failure. Resolves once the refresh has landed or failed again. */
  retry(): Promise<void> {
    if (this.#destroyed) return Promise.resolve();
    clearTimeout(this.#refreshTimer);
    this.#refreshTimer = undefined;
    return this.#refresh();
  }

  /** Loads the batch that holds this row, unless it is loaded or loading already. A failure shows only through `error`. */
  async loadRow(index: number): Promise<void> {
    const results = this.#results;
    if (results) await this.#loadBatch(results, this.#batchOf(index)).catch(() => undefined);
  }

  /** Undefined when the list moved on to newer results while loading. */
  async getOrLoadEntryByIndex(index: number): Promise<IEntry | undefined> {
    const results = this.#results;
    if (!results) return undefined;
    await this.#loadBatch(results, this.#batchOf(index));
    return results === this.#results ? results.entries.get(index) : undefined;
  }

  /** The index of a row in `results`, or -1 when it isn't there. In gloss order, an entry's id alone means its first row. */
  async getOrLoadEntryIndex(id: string): Promise<number> {
    const results = this.#results;
    if (!results) return -1;
    const known = results.indexById.get(id);
    if (known !== undefined) return known;

    let lookup = results.indexLookups.get(id);
    if (!lookup) {
      lookup = this.#lookUpIndex(id, results.query)
        .then(index => {
          // A batch that loaded meanwhile shows the entry where the list has it, which wins over a newer answer.
          if (!results.indexById.has(id)) results.indexById.set(id, index);
          return results.indexById.get(id)!;
        })
        .finally(() => results.indexLookups.delete(id));
      results.indexLookups.set(id, lookup);
    }
    const index = await lookup;
    // The list may have moved on to newer results while we asked.
    return results === this.#results ? index : -1;
  }

  /** The letters of `results`, or undefined when the list moved on to newer results while asking. */
  async loadLetters(): Promise<IEntryLetter[] | undefined> {
    const results = this.#results;
    if (!results) return undefined;
    const search = results.query.search || undefined;
    const gloss = glossOptions(results.query, 0, 0);
    const letters = await (gloss
      ? this.api.getGlossLetters(search, gloss)
      : this.api.getEntryLetters(search, this.#queryOptions(results.query, 0, 0)));
    return results === this.#results ? letters : undefined;
  }

  /**
   * The entry after this one in `results`, or the first entry when it isn't there. Undefined when there is no such entry.
   * A refresh during the lookups makes both indexes meaningless, so they start again on the new results.
   */
  async getNextEntry(id: string | undefined): Promise<IEntry | undefined> {
    // only refreshes landing during every lookup make it give up
    for (let attempt = 0; attempt < 10; attempt++) {
      const results = this.#results;
      if (!results) return undefined;
      const index = id ? await this.getOrLoadEntryIndex(id) : -1;
      if (results !== this.#results) continue;
      if (index + 1 >= results.count) return undefined;
      const entry = await this.getOrLoadEntryByIndex(index + 1);
      if (results !== this.#results) continue;
      return entry;
    }
    return undefined;
  }

  #lookUpIndex(rowId: string, query: EntryQuery): Promise<number> {
    const {entryId, senseId} = parseRowId(rowId);
    const search = query.search || undefined;
    const gloss = glossOptions(query, 0, 0);
    return gloss
      ? this.api.getGlossRowIndex(entryId, senseId, search, gloss)
      : this.api.getEntryIndex(entryId, search, this.#queryOptions(query, 0, 0));
  }

  #refreshAfter(ms: number): void {
    clearTimeout(this.#refreshTimer);
    this.#refreshTimer = setTimeout(() => {
      this.#refreshTimer = undefined;
      void this.#refresh();
    }, ms);
  }

  #queryDebounceMs(): number {
    const length = this.options.query().search.trim().length;
    return length > 0 && length < 3 ? SHORT_SEARCH_DEBOUNCE_MS : QUERY_DEBOUNCE_MS;
  }

  async #refresh(): Promise<void> {
    const refreshId = ++this.#latestRefresh;
    const query = this.options.query();
    const queryKey = this.#queryKey;
    const queryChanged = queryKey !== this.#results?.queryKey;
    // A changed query shows its top. A data change reloads the rows on screen, so the list stays where it is.
    const [firstRow, lastRow] = queryChanged ? [0, 0] : this.options.renderedRows();
    const firstBatch = this.#batchOf(firstRow);
    const batchCount = this.#batchOf(lastRow) - firstBatch + 1;
    // Older refreshes can't land anymore, so a revert to the shown query stops the progress bar.
    this.#querying = queryChanged;

    const fetched = await this.#fetchCountAndRows(query, firstBatch * this.batchSize, batchCount * this.batchSize)
      .catch((e: unknown) => ({error: toError(e)}));
    // Refreshes can overlap, and only the newest one counts. A query that changed meanwhile has its own refresh coming.
    if (refreshId !== this.#latestRefresh || queryKey !== this.#queryKey) return;

    this.#querying = false;
    if (this.#dataChangedDuringQuery) {
      this.#dataChangedDuringQuery = false;
      this.#refreshAfter(DATA_CHANGE_DEBOUNCE_MS);
    }
    if ('error' in fetched) {
      this.#error = fetched.error;
      return;
    }

    const results: LoadedResults = {
      query,
      queryKey,
      refreshId,
      count: fetched.count,
      noGlossFrom: fetched.noGlossFrom,
      entries: new SvelteMap(),
      rowIds: new SvelteMap(),
      indexById: new SvelteMap(),
      batchLoads: new SvelteMap(),
      indexLookups: new SvelteMap(),
    };
    const offset = firstBatch * this.batchSize;
    this.#storeRows(results, offset, fetched.rows);
    // The count and the rows are separate queries, so a change between them can leave a batch short. Such a batch stays unloaded.
    const rowsEnd = offset + fetched.rows.length;
    for (let batch = firstBatch; batch < firstBatch + batchCount; batch++) {
      if (Math.min((batch + 1) * this.batchSize, fetched.count) <= rowsEnd) results.batchLoads.set(batch, Promise.resolve());
    }
    // One assignment, so the list swaps from the old results to the new ones in a single update.
    this.#results = results;
    this.#error = undefined;
  }

  #loadBatch(results: LoadedResults, batch: number): Promise<void> {
    let load = results.batchLoads.get(batch);
    if (!load) {
      const offset = batch * this.batchSize;
      load = this.#fetchRows(results.query, offset, this.batchSize).then(
        rows => {
          this.#storeRows(results, offset, rows);
          // A change since the count can leave a batch short; it loads again the next time its rows are shown.
          if (offset + rows.length < Math.min(offset + this.batchSize, results.count)) results.batchLoads.delete(batch);
        },
        (e: unknown) => {
          results.batchLoads.delete(batch);
          // While a new query is pending, the notice would blame it; its results replace these anyway.
          if (results === this.#results && !this.loading) this.#error = toError(e);
          throw e;
        },
      );
      results.batchLoads.set(batch, load);
    }
    return load;
  }

  // Rows that arrive after the list moved on land in the old results, which nothing shows anymore.
  #storeRows(results: LoadedResults, offset: number, rows: Row[]): void {
    rows.forEach(({id, entry}, i) => {
      // past the count, where the list has no row (or the create row), after a change since the count
      if (offset + i >= results.count) return;
      results.entries.set(offset + i, entry);
      results.rowIds.set(offset + i, id);
      results.indexById.set(id, offset + i);
    });
  }

  async #fetchCountAndRows(query: EntryQuery, offset: number, count: number): Promise<{count: number, noGlossFrom?: number, rows: Row[]}> {
    const [total, rows] = await Promise.all([
      countRows(this.api, query),
      this.#fetchRows(query, offset, count),
    ]);
    return {...total, rows};
  }

  async #fetchRows(query: EntryQuery, offset: number, count: number): Promise<Row[]> {
    const gloss = glossOptions(query, offset, count);
    if (gloss) {
      const rows = await this.api.getGlossRows(query.search || undefined, gloss);
      return rows.map(({entry, senseId}) => ({id: rowIdOf(entry.id, senseId), entry}));
    }
    const options = this.#queryOptions(query, offset, count);
    const entries = await (query.search
      ? this.api.searchEntries(query.search, options)
      : this.api.getEntries(options));
    return entries.map(entry => ({id: entry.id, entry}));
  }

  #queryOptions(query: EntryQuery, offset: number, count: number): IQueryOptions {
    return {
      count,
      offset,
      ...filterOptions(query),
      order: {
        // gloss order has its own calls, see glossOptions
        field: query.sort && query.sort.field !== GLOSS_SORT ? query.sort.field : SortField.SearchRelevance,
        writingSystem: query.sort?.writingSystem ?? 'default',
        ascending: query.sort?.dir !== 'desc',
      },
    };
  }

  #batchOf(index: number): number {
    return Math.floor(index / this.batchSize);
  }
}
