import {SortField} from '$lib/dotnet-types';

/** One row per sense, so it isn't a `SortField`: those sort entries. */
export const GLOSS_SORT = 'Gloss';
export type ListSortField = SortField | typeof GLOSS_SORT;

export type SortDirection = 'asc' | 'desc';

export const sortOptions = [
  {field: SortField.SearchRelevance, dir: 'asc'},
  {field: SortField.Headword, dir: 'asc'},
  {field: SortField.Headword, dir: 'desc'},
  {field: GLOSS_SORT, dir: 'asc'},
] as const;

export type SortChoice = Pick<SortConfig, 'field' | 'dir'>;

export interface SortConfig {
  field: ListSortField;
  dir: SortDirection;
  /**
   * Writing system to sort by and to display in the entry list: a vernacular one, or for glosses an analysis one.
   * Chosen separately via the writing-system pill; undefined means the project's
   * default vernacular — the historical behavior.
   */
  writingSystem?: string;
  /** For glosses: the vernacular writing system to show, and to sort rows with the same gloss by. */
  headwordWs?: string;
}
