import {useProjectContext} from '$project/project-context.svelte';
import type {IMiniLcmJsInvokable} from '$lib/dotnet-types';
import {emptyListQuery, type ListFilters, type ListQuery} from './list-query';

type ItemFilter = 'semanticDomain' | 'partOfSpeech' | 'publication';
type ItemIds = Partial<Record<ItemFilter, string>>;

interface SavedState {
  query: Omit<ListQuery, 'filters'> & {filters: Omit<ListFilters, ItemFilter>};
  /** Only ids, because the items can be renamed or deleted before they are read again. */
  itemIds: ItemIds;
  selectedId: string;
}

const symbol = Symbol.for('fw-lite-browse-state');

/** The one place that knows what the word list shows, kept while the project is open and over a reload. */
export function useBrowseState(): BrowseState {
  const projectContext = useProjectContext();
  return projectContext.getOrAdd(symbol, () => new BrowseState(`browse-state:${projectContext.projectType}:${projectContext.projectCode}`));
}

export class BrowseState {
  query = $state<ListQuery>(emptyListQuery());
  /** The selected entry. The URL has it too while the word list is open; this one outlasts a trip to another page. */
  selectedId = $state('');
  /** Saved filters that still have to be looked up, and the filters they belong to: a reset drops them. */
  #waiting = $state.raw<{itemIds: ItemIds, filters: ListFilters}>();

  constructor(private readonly storageKey: string) {
    const saved = this.#read();
    if (!saved) return;
    const empty = emptyListQuery();
    this.query = {...empty, ...saved.query, filters: {...empty.filters, ...saved.query?.filters}};
    this.selectedId = saved.selectedId ?? '';
    if (Object.values(saved.itemIds ?? {}).some(id => id)) this.#waiting = {itemIds: saved.itemIds!, filters: this.query.filters};
  }

  /** False while {@link query} lacks a saved filter that {@link lookUpFilters} brings back. */
  get filtersReady(): boolean {
    return this.#waiting?.filters !== this.query.filters;
  }

  /** Brings back the saved filters on items that the project still has. */
  async lookUpFilters(api: IMiniLcmJsInvokable): Promise<void> {
    if (this.filtersReady) return;
    const {itemIds, filters} = this.#waiting!;
    const find = async <T extends {id: string}>(id: string | undefined, getAll: () => Promise<T[]>) =>
      id ? (await getAll()).find(item => item.id === id) : undefined;
    try {
      const [semanticDomain, partOfSpeech, publication] = await Promise.all([
        find(itemIds.semanticDomain, () => api.getSemanticDomains()),
        find(itemIds.partOfSpeech, () => api.getPartsOfSpeech()),
        find(itemIds.publication, () => api.getPublications()),
      ]);
      // What the user picked meanwhile wins
      filters.semanticDomain ??= semanticDomain;
      filters.partOfSpeech ??= partOfSpeech;
      filters.publication ??= publication;
    } finally {
      this.#waiting = undefined;
    }
  }

  /** Session storage: a reload keeps the list as it was, a new start of the app shows all words again. */
  save(): void {
    const {semanticDomain, partOfSpeech, publication, ...filters} = this.query.filters;
    const waiting = this.filtersReady ? undefined : this.#waiting?.itemIds;
    const state: SavedState = {
      query: {...this.query, filters},
      itemIds: {
        semanticDomain: semanticDomain?.id ?? waiting?.semanticDomain,
        partOfSpeech: partOfSpeech?.id ?? waiting?.partOfSpeech,
        publication: publication?.id ?? waiting?.publication,
      },
      selectedId: this.selectedId,
    };
    try {
      sessionStorage.setItem(this.storageKey, JSON.stringify(state));
    } catch (error) {
      console.warn('Could not keep the word list state for a reload', error);
    }
  }

  #read(): Partial<SavedState> | undefined {
    try {
      return JSON.parse(sessionStorage.getItem(this.storageKey) ?? 'null') as Partial<SavedState> ?? undefined;
    } catch {
      return undefined;
    }
  }
}
