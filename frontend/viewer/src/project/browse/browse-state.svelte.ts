import type {IPartOfSpeech, IPublication, ISemanticDomain, ViewBase} from '$lib/dotnet-types';
import {usePartsOfSpeech, usePublications, useSemanticDomains} from '$project/data';
import {useProjectContext} from '$project/project-context.svelte';
import type {Op} from './filter/field-filter';
import type {CommentFilter, MissingOption, SelectedField} from './filter/filter-types';
import {viewDefaultMorphTypeFilter, type MorphTypeFilter} from './filter/morph-type-filter';
import type {SortChoice} from './sort/options';

type ItemList<T> = {readonly current: T[]; readonly loaded: boolean};

const symbol = Symbol.for('fw-lite-browse-state');
/** Search, filters and sort of the browse view, kept for as long as the project is open. */
export function useBrowseState(): BrowseState {
  const projectContext = useProjectContext();
  const semanticDomains = useSemanticDomains();
  const partsOfSpeech = usePartsOfSpeech();
  const publications = usePublications();
  return projectContext.getOrAdd(symbol, () => new BrowseState(semanticDomains, partsOfSpeech, publications));
}

export class BrowseState {
  search = $state('');
  sortChoice = $state<SortChoice>();
  /** Writing system to sort/display by, chosen separately from the sort field/direction. Undefined = the current view's first vernacular. */
  sortWs = $state<string>();
  missingField = $state<MissingOption | null>(null);
  selectedField = $state<SelectedField | null>(null);
  /** Undefined = all of the selected field's writing systems */
  selectedWs = $state<string[]>();
  fieldFilterValue = $state('');
  filterOp = $state<Op>('contains');
  includeSubDomains = $state(false);
  #unreadComments = $state(false);
  #otherCommentFilter = $state<Exclude<CommentFilter, 'unread'> | null>(null);
  #morphTypes = $state<{base: ViewBase, filter: MorphTypeFilter}>();
  #semanticDomain = $state<ISemanticDomain>();
  #partOfSpeech = $state<IPartOfSpeech>();
  #publication = $state<IPublication>();

  constructor(
    private semanticDomains: ItemList<ISemanticDomain>,
    private partsOfSpeech: ItemList<IPartOfSpeech>,
    private publications: ItemList<IPublication>,
  ) {}

  // These read through the current list, so a pick deleted (e.g. by sync) since it was made is dropped.
  get semanticDomain() { return stillListed(this.#semanticDomain, this.semanticDomains); }
  set semanticDomain(value) { this.#semanticDomain = value; }
  get partOfSpeech() { return stillListed(this.#partOfSpeech, this.partsOfSpeech); }
  set partOfSpeech(value) { this.#partOfSpeech = value; }
  get publication() { return stillListed(this.#publication, this.publications); }
  set publication(value) { this.#publication = value; }

  // Shared with the toolbar's unread badge, so it holds the 'unread' choice of commentFilter
  get unreadComments() { return this.#unreadComments; }
  set unreadComments(value: boolean) {
    this.#unreadComments = value;
    if (value) this.#otherCommentFilter = null;
  }
  get commentFilter(): CommentFilter | null { return this.#unreadComments ? 'unread' : this.#otherCommentFilter; }
  set commentFilter(value: CommentFilter | null) {
    this.unreadComments = value === 'unread';
    this.#otherCommentFilter = value === 'unread' ? null : value;
  }

  // Views act as presets, so a pick only holds in the view base it was made in
  morphTypes(base: ViewBase): MorphTypeFilter {
    return this.#morphTypes?.base === base ? this.#morphTypes.filter : viewDefaultMorphTypeFilter(base);
  }
  setMorphTypes(base: ViewBase, filter: MorphTypeFilter) {
    this.#morphTypes = {base, filter};
  }

  resetFilters() {
    this.search = '';
    this.clearFilters();
  }

  /** Everything but the search */
  clearFilters() {
    this.missingField = null;
    // null tells FieldSelect to fall back to its default field
    this.selectedField = null;
    this.selectedWs = undefined;
    this.fieldFilterValue = '';
    this.filterOp = 'contains';
    this.includeSubDomains = false;
    this.semanticDomain = undefined;
    this.partOfSpeech = undefined;
    this.publication = undefined;
    this.commentFilter = null;
    this.#morphTypes = undefined;
  }
}

function stillListed<T extends {id: string}>(selected: T | undefined, list: ItemList<T>): T | undefined {
  if (!selected) return undefined;
  // read current first: it starts the lazy fetch that `loaded` waits on
  const items = list.current;
  if (!list.loaded) return selected;
  return items.find(item => item.id === selected.id);
}
