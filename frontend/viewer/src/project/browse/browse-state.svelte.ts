import {useProjectContext} from '$project/project-context.svelte';
import {emptyListQuery, noFilters, type ListQuery} from './list-query';

interface SavedState {
  query: ListQuery;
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

  constructor(private readonly storageKey: string) {
    const saved = this.#read();
    if (!saved) return;
    const empty = emptyListQuery();
    this.query = {...empty, ...saved.query, filters: {...empty.filters, ...saved.query?.filters}};
    this.selectedId = saved.selectedId ?? '';
  }

  /** Back to the view's defaults, keeping the search text. */
  clearFilters(): void {
    this.query.filters = noFilters();
  }

  /** Session storage: a reload keeps the list as it was, a new start of the app shows all words again. */
  save(): void {
    const state: SavedState = {query: this.query, selectedId: this.selectedId};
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
