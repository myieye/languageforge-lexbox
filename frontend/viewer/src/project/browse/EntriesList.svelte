<script lang="ts">
  import {SortField, type IEntry, type IEntryLetter, type IPartOfSpeech, type IPublication, type ISemanticDomain} from '$lib/dotnet-types';
  import {watch} from 'runed';
  import EntryRow from './EntryRow.svelte';
  import Button from '$lib/components/ui/button/button.svelte';
  import ListItem from '$lib/components/ListItem.svelte';
  import EntriesListEmptyState from './EntriesListEmptyState.svelte';
  import {cn} from '$lib/utils';
  import {IsMobile} from '$lib/hooks/is-mobile.svelte';
  import {formatNumber} from '$lib/components/ui/format';
  import {plural, t} from 'svelte-i18n-lingui';
  import DevContent from '$lib/layout/DevContent.svelte';
  import PrimaryNewEntryButton from '../PrimaryNewEntryButton.svelte';
  import {useDialogsService} from '$lib/services/dialogs-service';
  import {useProjectEventBus} from '$lib/services/event-bus';
  import EntryMenu from './EntryMenu.svelte';
  import FabContainer from '$lib/components/fab/fab-container.svelte';
  import {VList, type VListHandle} from 'virtua/svelte';
  import {GLOSS_SORT, type SortConfig} from './sort/options';
  import {parseRowId, rowIdOf} from './row-id';
  import {AppNotification} from '$lib/notifications/notifications';
  import {Icon} from '$lib/components/ui/icon';
  import {useProjectContext} from '$project/project-context.svelte';
  import {countRows, EntryLoaderService, type EntryQuery, type EntryResults} from '$lib/services/entry-loader-service.svelte';
  import {onDestroy, tick, untrack} from 'svelte';
  import {useProjectStats} from '$project/data/project-stats';
  import type {Attachment} from 'svelte/attachments';
  import {useViewService} from '$lib/views/view-service.svelte';
  import {useCustomFieldService, useWritingSystemService} from '$project/data';
  import {useFeatures} from '$lib/services/feature-service';
  import {useDelayedIndicator} from '$lib/utils/delayed-indicator.svelte';
  import {escapeGridifyValue} from './filter/field-filter';
  import {SelectedEntryFollower} from './selected-entry-follower.svelte';
  import ShowSelectedButton from './ShowSelectedButton.svelte';
  import LetterFinder from './LetterFinder.svelte';
  import {canFindLetters, findAgain, letterOfRow, MIN_LETTERS} from './letter-finder';
  import {focusWhenLoaded} from '$lib/utils/focus-when-loaded';
  import HiddenByFilter from './HiddenByFilter.svelte';
  import {highlightSearchMatches} from '$lib/utils/search-highlight';
  import {pt} from '$lib/views/view-text';
  import {foldText} from '$lib/utils/text-match';
  import type {SearchMoreFieldsMode} from './SearchFilter.svelte';
  import {ExtraSearchFields} from '$lib/dotnet-types/generated-types/MiniLcm/ExtraSearchFields';
  import {SearchQuery} from '$lib/dotnet-types/generated-types/MiniLcm/SearchQuery';
  import {ReviewSigns} from '$project/review/review-signs.svelte';
  import {useReviewsInUse} from '$project/review/reviews-in-use.svelte';

  let {
    search = '',
    selectedEntryId = undefined,
    selectedSenseId = undefined,
    publication = undefined,
    partOfSpeech = undefined,
    semanticDomain = undefined,
    sort,
    onSelectEntry,
    gridifyFilter = undefined,
    clearedGridifyFilter = undefined,
    needsReview = false,
    matchDiacritics = $bindable(false),
    previewDictionary = false,
    disableNewEntry = false,
    entryCount = $bindable(null),
    filtersActive = false,
    onClearFilters = undefined,
    onShowAll = undefined,
    moreFieldsMode = $bindable('off'),
    letterFinder = false,
  }: {
    search?: string;
    selectedEntryId?: string;
    /** The sense whose row is selected, in gloss order. */
    selectedSenseId?: string;
    publication?: IPublication;
    partOfSpeech?: IPartOfSpeech;
    semanticDomain?: ISemanticDomain;
    sort?: SortConfig;
    /** In gloss order, with the sense that the row stands for. */
    onSelectEntry: (entry?: IEntry, senseId?: string, stepped?: boolean) => void;
    gridifyFilter?: string;
    /** What is left of `gridifyFilter` after `onClearFilters`. */
    clearedGridifyFilter?: string;
    /** Only words that nobody reviewed, or that changed since. */
    needsReview?: boolean;
    matchDiacritics?: boolean;
    previewDictionary?: boolean,
    disableNewEntry?: boolean,
    entryCount?: number | null,
    /** The user narrowed the list with a filter, beyond what the view does by itself. */
    filtersActive?: boolean,
    /** Given both, the list says how many entries `gridifyFilter` hides and offers to bring them back. */
    onClearFilters?: () => void,
    onShowAll?: () => void,
    /** Whether a search also lists results from definitions, examples, notes and custom fields, in a section after the word results. */
    moreFieldsMode?: SearchMoreFieldsMode,
    /** Offer a button that goes to a letter, while the list is long and in headword order. */
    letterFinder?: boolean,
  } = $props();
  const projectContext = useProjectContext();
  const miniLcmApi = $derived(projectContext.maybeApi);
  const dialogsService = useDialogsService();
  const projectEventBus = useProjectEventBus();
  const viewService = useViewService();
  const writingSystemService = useWritingSystemService();
  const customFieldService = useCustomFieldService();
  const features = useFeatures();

  const selectedRowId = $derived(selectedEntryId && sort?.field === GLOSS_SORT ? rowIdOf(selectedEntryId, selectedSenseId) : selectedEntryId);

  let vList = $state<VListHandle>();
  const BUFFER_PX = 450;
  // Without it, virtua leaves out the buffer until it has measured a full screen of rows, and never adds it if the list shrinks before that
  const ROW_PX = 86;

  function renderedRows(): [first: number, last: number] {
    if (!vList) return [0, 0];
    const top = vList.getScrollOffset();
    const bottom = top + vList.getViewportSize();
    return [vList.findItemIndex(Math.max(0, top - BUFFER_PX)), vList.findItemIndex(bottom + BUFFER_PX)];
  }

  const loaderOptions = {
    query: () => ({search, sort, gridifyFilter, matchDiacritics, needsReview: needsReview || undefined}),
    renderedRows,
    // the sort writing system can default to the view's first vernacular, and the view also filters and shows the rows
    ready: () => writingSystemService.loaded && viewService.ready,
  };
  let entryLoader = $derived(!miniLcmApi ? undefined : untrack(() => new EntryLoaderService(miniLcmApi, loaderOptions)));
  watch(
    () => entryLoader,
    (_current, previous) => previous?.destroy()
  );
  onDestroy(() => entryLoader?.destroy());

  // Everything shown comes from `results`, so the rows, the create row and the empty state always change together.
  const results = $derived(entryLoader?.results);
  const shownSearch = $derived(results?.query.search ?? '');
  const shownMatchDiacritics = $derived(results?.query.matchDiacritics ?? matchDiacritics);
  const shownSort = $derived(results ? results.query.sort : sort);
  const shownSortWs = $derived(shownSort?.writingSystem);
  const glossOrder = $derived(shownSort?.field === GLOSS_SORT);
  const glossLanguage = $derived.by(() => {
    const ws = glossOrder ? writingSystemService.analysis.find(({wsId}) => wsId === shownSortWs) : undefined;
    return ws?.name || shownSortWs || '';
  });
  /** What the rows need to show, by the order they are in. */
  const rowProps = $derived({
    tabindex: -1, // see onListFocus
    ...(glossOrder ? {glossWs: shownSortWs, sortWs: shownSort?.headwordWs} : {sortWs: shownSortWs, previewDictionary}),
  });
  const canCreateFromSearch = $derived(shownSearch.trim() && !disableNewEntry && features.write);
  const stats = useProjectStats();
  const emptyDictionary = $derived(!shownSearch && stats.current?.totalEntryCount === 0 && !disableNewEntry && features.write);

  // "Add to dictionary" is offered only for a word the dictionary doesn't have yet, so the row never sits
  // under the very word it offers to add. Same spelling counts: case is ignored, diacritics are not.
  // Forms are compared with their morph markers, as the new word dialog reads them: the prefix "in-" is not the word "in".
  function isHeadwordOf(entry: IEntry, foldedText: string): boolean {
    return writingSystemService.vernacularNoAudio.some(({wsId}) =>
      [writingSystemService.headword(entry, wsId), writingSystemService.headword({...entry, citationForm: {}}, wsId)]
        .some(form => !!form && foldText(form, {matchDiacritics: true}) === foldedText));
  }
  // The answer belongs to the results it was worked out for; until it is in, no row is offered.
  let headwordCheck = $state.raw<{results: EntryResults, exists: boolean}>();
  watch(() => [results, canCreateFromSearch, miniLcmApi] as const, () => {
    const checked = results;
    if (!checked || !canCreateFromSearch || !miniLcmApi) return;
    const text = checked.query.search.trim();
    const foldedText = foldText(text, {matchDiacritics: true});
    const loaded = [...checked.entries.values()];
    // Among the loaded rows the answer is free. A miss there is only final when they are all the dictionary has for the text.
    if (loaded.some(entry => isHeadwordOf(entry, foldedText))) {
      headwordCheck = {results: checked, exists: true};
    } else if (!checked.query.gridifyFilter && !checked.query.needsReview && loaded.length === checked.count) {
      headwordCheck = {results: checked, exists: false};
    } else {
      // A filter may hide the word, or it may sit in a row that isn't loaded: ask for it, unfiltered.
      const options = {
        offset: 0, count: 5, matchDiacritics: true,
        order: {field: SortField.SearchRelevance, writingSystem: 'default', ascending: true},
      };
      // The best matches cover forms with morph markers. FieldWorks projects rank them by one writing system only,
      // so the same spelling in any of them is asked for as well.
      const sameSpelling = writingSystemService.vernacularNoAudio.flatMap(({wsId}) =>
        ['LexemeForm', 'CitationForm'].map(field => `${field}[${wsId}]#i=${escapeGridifyValue(text)}`)).join('|');
      void Promise.all([
        miniLcmApi.searchEntries(text, options),
        miniLcmApi.searchEntries(text, {...options, filter: {gridifyFilter: sameSpelling}}),
      ]).then(candidates => {
        headwordCheck = {results: checked, exists: candidates.flat().some(entry => isHeadwordOf(entry, foldedText))};
      });
    }
  });
  const searchIsNewWord = $derived(headwordCheck?.results === results && !headwordCheck?.exists);
  const showCreateRow = $derived(!!canCreateFromSearch && !!results && searchIsNewWord);

  // How many entries the offered button would bring back: the same count again with the filter it leaves.
  // Until it is in, nothing is claimed.
  let hidden = $state.raw<{query: EntryQuery, count: number, nothingAtAll: boolean}>();
  const saysWhatIsHidden = $derived(!!onClearFilters && !!onShowAll);
  const filterAfterButton = $derived(filtersActive ? clearedGridifyFilter : undefined);
  watch(() => [results, saysWhatIsHidden, miniLcmApi, filterAfterButton] as const, ([shown, wanted, api, gridifyFilter]) => {
    if (!shown || !wanted || !api || (!shown.query.gridifyFilter && !shown.query.needsReview)) return;
    const isCurrent = () => shown === results && gridifyFilter === filterAfterButton;
    const countWith = async (gridifyFilter?: string) => (await countRows(api, {...shown.query, gridifyFilter, needsReview: undefined})).count;
    void countWith(gridifyFilter).then(async total => {
      const count = Math.max(0, total - shown.count);
      // Clearing the filters is also the way to what only the view hides, so that is asked too
      const nothingAtAll = !total && !(gridifyFilter && await countWith());
      if (isCurrent()) hidden = {query: shown.query, count, nothingAtAll};
    }).catch((error: unknown) => {
      console.error('Failed to count the entries hidden by filters', error);
      if (isCurrent()) hidden = undefined;
    });
  });
  // Another sort order of the entries hides just as many, so the line stays put.
  const knownHidden = $derived(hidden && results && hidden.query.search === results.query.search
    && hidden.query.gridifyFilter === results.query.gridifyFilter
    && (hidden.query.sort?.field === GLOSS_SORT) === glossOrder
    && hidden.query.needsReview === results.query.needsReview
    && hidden.query.matchDiacritics === results.query.matchDiacritics ? hidden : undefined);
  const hiddenCount = $derived(knownHidden?.count ?? 0);

  // --- Results from definitions, examples, notes and custom fields: a second section under the word results ---
  // Definitions, examples, their translations, notes and custom fields, minus the entries the word results have.
  const MORE_SEARCH_FIELDS = ExtraSearchFields.AllOnly;
  const MORE_COUNT_CAP = 100;
  // The rule of MiniLcm SearchQuery.SupportsExtraFields: enough letters, combining marks not counted.
  function supportsMoreFields(text: string): boolean {
    return [...text.trim().normalize('NFC')].filter(char => !/\p{Mn}/u.test(char)).length >= SearchQuery.MinExtraFieldsQueryLength;
  }
  const moreFields = $derived(moreFieldsMode !== 'off');
  // The section follows the word results on screen, so it never runs ahead of them.
  const moreQuery = $derived<EntryQuery | undefined>(results && supportsMoreFields(results.query.search)
    ? {...results.query, searchFields: MORE_SEARCH_FIELDS} : undefined);
  const moreLoaderOptions = {
    query: () => moreQuery ?? {search: '', sort: undefined, gridifyFilter: undefined, matchDiacritics: false},
    renderedRows: (): [number, number] => {
      const [first, last] = renderedRows();
      return [Math.max(0, first - moreStart), Math.max(0, last - moreStart)];
    },
    ready: () => !!moreQuery,
  };
  // A boolean, so the loader lives across searches and keeps its rows on screen while the next ones load.
  const hasMoreQuery = $derived(!!moreQuery);
  const moreLoader = $derived(!miniLcmApi || !moreFields || !hasMoreQuery ? undefined
    : untrack(() => new EntryLoaderService(miniLcmApi, moreLoaderOptions)));
  watch(
    () => moreLoader,
    (_current, previous) => previous?.destroy()
  );
  onDestroy(() => moreLoader?.destroy());
  const moreResults = $derived(moreLoader?.results);
  // Rows of an earlier search stay until the new ones are in.
  const morePending = $derived(!!moreLoader?.loading && !moreLoader.error);
  const moreFailed = $derived(!!moreLoader?.error);
  // Rows of an earlier search would pass for this search's results, so a failure hides them.
  const moreMissing = $derived(moreFailed && !!moreLoader?.loading);
  let moreRetrying = $state(false);
  async function retryMore() {
    moreRetrying = true;
    await moreLoader?.retry();
    moreRetrying = false;
  }

  // While the section is closed, a capped count says whether opening it would find anything, and how much.
  // Only where the count is cheap: a FieldWorks project has no index for it, so there the button is always offered.
  const countsInBackground = $derived(projectContext.projectType !== 'fwdata');
  let moreAvailable = $state<number>();
  let moreCounting = $state(false);
  let moreCountFailed = $state(false);
  let moreCountRun = 0;
  watch(() => [moreQuery, moreFields, countsInBackground, miniLcmApi] as const, ([query, shown, counts, api]) => {
    const run = ++moreCountRun;
    moreCounting = false;
    // Shown, the section's own results have the count; the last answer stays for its first load.
    if (shown) return;
    moreCountFailed = false;
    if (!query || !counts || !api) {
      moreAvailable = undefined;
      return;
    }
    moreCounting = true;
    void countRows(api, query, MORE_COUNT_CAP + 1).then(({count}) => {
      if (run === moreCountRun) moreAvailable = count;
    }).catch((error: unknown) => {
      console.error('Failed to count results in definitions, examples and notes', error);
      if (run !== moreCountRun) return;
      // the last number belongs to another search: offer the button without one
      moreAvailable = undefined;
      moreCountFailed = true;
    }).finally(() => {
      if (run === moreCountRun) moreCounting = false;
    });
  });
  const offerMoreFields = $derived(countsInBackground && !moreCountFailed ? !!moreAvailable : true);

  const shownMoreCount = $derived(moreMissing ? undefined : moreFields ? moreResults?.count ?? moreAvailable : moreAvailable);
  const searchesCustomFields = $derived(customFieldService.searchable.length > 0);
  const moreSource = $derived(searchesCustomFields ? $t`In definitions, examples, notes and custom fields` : $t`In definitions, examples and notes`);
  const moreTitle = $derived.by(() => {
    if (moreMissing) return $t`Couldn't load more results`;
    if (shownMoreCount === undefined) {
      if (moreFields) return $t`Searching...`;
      return searchesCustomFields ? $t`Search definitions, examples, notes and custom fields` : $t`Search definitions, examples and notes`;
    }
    if (shownMoreCount === 0) return $t`No more results`;
    if (shownMoreCount > MORE_COUNT_CAP && !moreResults) return $t`Over ${MORE_COUNT_CAP} more results`;
    return $plural(shownMoreCount, {one: '# more result', other: '# more results'});
  });
  const moreBusy = $derived(moreFields ? morePending || moreRetrying || (!moreResults && !moreFailed) : moreCounting);
  // Off: the button, when there is something to find. Auto: the label, also while searching and without results,
  // since the user just asked. Always on: the label only when it has results, so most searches end as they did.
  const showMoreSection = $derived(!!moreQuery && (
    moreFieldsMode === 'off' ? offerMoreFields : moreFieldsMode === 'auto' || moreFailed ? true : moreResults?.count !== 0));
  const moreFirstLoad = $derived(moreFields && !moreResults);
  // A first load stands in a few skeleton rows: as many as the count promised, up to 3.
  const moreRowCount = $derived(!moreFields || !showMoreSection || moreMissing ? 0
    : moreResults ? moreResults.count : Math.min(moreAvailable ?? 2, 3));

  let revealMoreFields = false;
  async function showMoreFields() {
    moreFieldsMode = 'auto';
    revealMoreFields = true;
    // The button is gone, so focus goes to the label that took its place: the next Tab reaches the section's first row.
    await tick();
    tableElem?.querySelector<HTMLElement>('[data-more-label]')?.focus({preventScroll: true});
  }
  // The pressed section is brought up once it has rows, unless it already sits in the upper part of the list.
  watch(() => moreResults, () => {
    if (!revealMoreFields || !moreResults || !vList) return;
    revealMoreFields = false;
    if (!moreResults.count) return;
    const labelIndex = moreStart - 1;
    if (vList.getItemOffset(labelIndex) - vList.getScrollOffset() < vList.getViewportSize() * 0.4) return;
    // A smooth scroll that has no room to move leaves the list shifted, so that the first row of the next results is cut off
    const canMove = vList.getScrollOffset() + vList.getViewportSize() < vList.getScrollSize() - 1;
    const smooth = canMove && !window.matchMedia('(prefers-reduced-motion: reduce)').matches;
    vList.scrollToIndex(labelIndex, {align: 'start', smooth});
  });

  // Without a search an empty list is one centered line. With one, the list keeps its shape: a status line
  // where the results would be, then the same rows as after any results.
  const emptySearch = $derived(results?.count === 0 && !!shownSearch.trim());
  type ExtraRow = 'empty' | 'create' | 'more-label';
  const extraRows = $derived<ExtraRow[]>([
    ...(emptySearch ? ['empty' as const] : []),
    ...(showCreateRow ? ['create' as const] : []),
    ...(showMoreSection ? ['more-label' as const] : []),
  ]);
  // The section's rows come last, after the word results and the rows above.
  const moreStart = $derived((results?.count ?? 0) + extraRows.length);

  // Before the first load there is no count, so a few rows stand in as skeletons.
  const skeletonRowCount = Math.ceil(Math.random() * 3) + 3;
  const rowCount = $derived(results ? moreStart + moreRowCount : skeletonRowCount);
  // A new array per results, so virtua asks for the row keys again.
  const rowIndexes = $derived.by(() => {
    void results;
    void moreResults;
    return Array.from({length: rowCount}, (_, index) => index);
  });
  function extraRowAt(index: number): ExtraRow | undefined {
    return results ? extraRows[index - results.count] : undefined;
  }
  // Keyed by entry, so a row's open menu or dialog can't end up acting on another entry after a refresh.
  // A batch loaded after the data changed can repeat an entry at a second row; only one of them may use its id.
  function rowKey(index: number): string {
    const extraRow = extraRowAt(index);
    if (extraRow) return `extra-${extraRow}`;
    if (results && index >= moreStart) {
      const moreIndex = index - moreStart;
      const moreId = moreResults?.rowIds.get(moreIndex);
      return moreId && moreResults?.indexById.get(moreId) === moreIndex ? `more-${moreId}` : `more-row-${moreIndex}`;
    }
    const id = results?.rowIds.get(index);
    return id && results?.indexById.get(id) === index ? id : `row-${index}`;
  }

  function isSelected(entry: IEntry, list: EntryResults | undefined, index: number): boolean {
    if (entry.id !== selectedEntryId) return false;
    // An entry has several rows in gloss order. Selected without a sense, it is at the row its lookup found.
    return !glossOrder || (!!selectedRowId && list?.indexById.get(selectedRowId) === index);
  }
  function selectRow(entry: IEntry, list: EntryResults | undefined, index: number, stepped = false) {
    onSelectEntry(entry, senseIdOf(list, index), stepped);
  }
  function senseIdOf(list: EntryResults | undefined, index: number): string | undefined {
    return parseRowId(list?.rowIds.get(index) ?? '').senseId;
  }

  // Read out when a search or filter lands; the rows themselves are virtualized and silent. An empty list announces itself.
  const resultsAnnouncement = $derived.by(() => {
    if (!results || (!shownSearch.trim() && !filtersActive)) return '';
    const parts = results.count ? [$plural(results.count, {one: '# result', other: '# results'})] : [];
    if (showMoreSection && !moreBusy && shownMoreCount !== undefined) parts.push(`${moreTitle}. ${moreSource}`);
    const amount = formatNumber(hiddenCount);
    if (results.count && hiddenCount) parts.push(filtersActive ? $t`${amount} hidden by filters.` : $t`${amount} hidden by this view.`);
    return parts.join('. ');
  });

  // Only while the project reviews words, so that others neither see nor load anything
  const reviewsInUse = useReviewsInUse();
  const reviewSigns = new ReviewSigns();
  watch(() => features.reviews && reviewsInUse.current && miniLcmApi
    ? {api: miniLcmApi, words: results, more: moreResults, loaded: (results?.entries.size ?? 0) + (moreResults?.entries.size ?? 0)} : undefined,
  shown => {
    if (!shown) return;
    if (shown.words) void reviewSigns.load(shown.api, shown.words.entries);
    if (shown.more) void reviewSigns.load(shown.api, shown.more.entries);
  });

  // A row without its entry loads it only after staying mounted a moment, so flinging past rows fetches nothing.
  function loadIfRowStays(index: number): Attachment {
    return () => {
      // Reading `results` re-arms the timer when they are replaced: a load started for the old ones is lost.
      if (!results) return;
      const timer = setTimeout(() => void entryLoader?.loadRow(index), 250);
      return () => clearTimeout(timer);
    };
  }
  function loadIfMoreRowStays(moreIndex: number): Attachment {
    return () => {
      if (!moreResults) return;
      const timer = setTimeout(() => void moreLoader?.loadRow(moreIndex), 250);
      return () => clearTimeout(timer);
    };
  }

  $effect(() => {
    entryCount = results?.count ?? null;
  });

  let retrying = $state(false);
  async function retry() {
    const previousError = entryLoader?.error;
    retrying = true;
    await entryLoader?.retry();
    retrying = false;
    // the watch below toasts only the first failure of a streak, but a click deserves an answer
    const error = entryLoader?.error;
    if (error && previousError && error !== previousError) AppNotification.error($t`Failed to load entries`, error.message);
  }

  // Once per failure streak: a retry that fails again keeps the notice up but doesn't toast again.
  watch(() => entryLoader?.error, (error, previous) => {
    if (error && !previous) AppNotification.error($t`Failed to load entries`, error.message);
  });
  // With results on screen, a failure keeps them up under a notice. Only a failed first load has nothing to show.
  const failedQuery = $derived(!!entryLoader?.error && !!results && entryLoader.loading);
  const failedRefresh = $derived(!!entryLoader?.error && !!results && !entryLoader.loading);

  // While a new query runs, the previous results stay on screen. A slow query gets a progress bar and dims them.
  const replacingResults = $derived(!!entryLoader?.querying && !!results);
  const progressBar = useDelayedIndicator(() => replacingResults, {showDelay: 400, minVisible: 200});
  // The bar may outlast the query by its minimum time; the dimming ends as soon as results land.
  const dimResults = $derived(progressBar.visible && replacingResults);

  let tableElem = $state<HTMLElement>();
  const moreRowsShown = $derived(moreFields && showMoreSection && !moreMissing && !!moreResults);
  let onMoreSettled: (() => void)[] = [];
  watch(() => morePending, pending => {
    if (pending) return;
    onMoreSettled.forEach(resolve => resolve());
    onMoreSettled = [];
  });
  /** The entry's row in the whole list: among the word results, or else in the section after them. -1 when it's in neither. */
  async function rowIndexOf(words: EntryLoaderService, id: string): Promise<number> {
    // loaded rows of the section are known not to be word results, which saves looking there
    const loadedIndex = moreRowsShown && !morePending ? moreResults?.indexById.get(id) ?? -1 : -1;
    if (loadedIndex >= 0 && !words.results?.indexById.has(id)) return moreStart + loadedIndex;
    const wordIndex = await words.getOrLoadEntryIndex(id);
    if (wordIndex >= 0) return wordIndex;
    // The section still has the rows of the last search or sort: its answer has to come from the new ones.
    if (morePending) await new Promise<void>(resolve => onMoreSettled.push(resolve));
    if (!moreRowsShown) return -1;
    const moreIndex = await moreLoader?.getOrLoadEntryIndex(id).catch(() => -1) ?? -1;
    return moreIndex >= 0 ? moreStart + moreIndex : -1;
  }
  const rowSource = $derived.by(() => {
    const words = entryLoader;
    return words && {
      get loading() { return words.loading; },
      get error() { return words.error; },
      get results() { return words.results; },
      get latestRefreshId() { return words.latestRefreshId; },
      getOrLoadEntryIndex: (id: string) => rowIndexOf(words, id),
    };
  });
  const follower = new SelectedEntryFollower({
    list: () => vList,
    loader: () => rowSource,
    selectedEntryId: () => selectedRowId,
    searchKey: () => search.trim() ? `${search}|${matchDiacritics}` : '',
  });
  // The section loads after the word results and moves with them, so its rows are looked up again then.
  watch(() => ({shown: moreRowsShown, moreResults, moreStart, wordCount: results?.count ?? 0}), (current, previous) => {
    if (current.shown || previous?.shown) void follower.onRowsMoved(Math.min(current.wordCount, previous?.wordCount ?? 0));
  });

  $effect(() => {
    if (tableElem) return follower.listenForUserScrollInput(tableElem);
  });

  // --- Going to a letter: where each letter starts in `results` ---
  const canShowLetters = $derived(letterFinder && canFindLetters(results));
  let letters = $state.raw<{results: EntryResults, letters: IEntryLetter[]}>();
  // Picked while the letters were older than the rows, so where it starts may have moved.
  let pickedFromOldLetters: {letter: IEntryLetter, letters: IEntryLetter[]} | undefined;
  let letterFinderOpen = $state(false);
  let topRow = $state(0);
  // Finding the letters sorts the whole project, so after an edit the last ones stay until the list moves or they are opened.
  let needsNewLetters = $state(true);
  watch(() => results, () => {
    needsNewLetters = (shownLetters?.length ?? 0) < MIN_LETTERS || letterFinderOpen || !!pickedFromOldLetters;
  });
  watch(() => [topRow, letterFinderOpen], () => {
    needsNewLetters = true;
  }, {lazy: true});
  let askedForLetters: EntryResults | undefined;
  watch(() => [results, canShowLetters, needsNewLetters] as const, () => {
    const asked = results;
    if (!asked || !canShowLetters || !needsNewLetters || !entryLoader || askedForLetters === asked) return;
    askedForLetters = asked;
    void entryLoader.loadLetters().catch((error: unknown) => {
      // The list works without them, so this isn't worth a message.
      console.error('Failed to load the letters of the list', error);
      return asked === results ? [] : undefined;
    }).then(loaded => {
      if (!loaded) return;
      letters = {results: asked, letters: loaded};
      const picked = pickedFromOldLetters;
      pickedFromOldLetters = undefined;
      const moved = picked && findAgain(picked.letter, picked.letters, loaded);
      if (!moved || moved.index === picked.letter.index || pickedRow !== picked.letter.index) return;
      jumpToLetter(moved);
      // not when the user has gone on to the search box meanwhile
      if (tableElem?.contains(document.activeElement)) focusPickedRow();
    });
  });
  const shownLetters = $derived(letters && letters.results.queryKey === results?.queryKey ? letters.letters : undefined);
  const showLetterFinder = $derived((canShowLetters && (shownLetters?.length ?? 0) >= MIN_LETTERS) || letterFinderOpen);
  // Another search or sort order has other letters. Derived, as an edit brings new results for the same query.
  const queryKey = $derived(results?.queryKey);
  watch(() => queryKey, () => {
    letterFinderOpen = false;
  });

  // The last letters can't reach the top of the list, so the picked one stays current while its row is on screen.
  let pickedRow = $state<number>();
  function onListMoved() {
    follower.onLayoutChange();
    if (!vList) return;
    const top = vList.getScrollOffset();
    // a few pixels in, since positions are fractions of a pixel
    topRow = vList.findItemIndex(top + 4);
    if (pickedRow === undefined) return;
    const pickedTop = vList.getItemOffset(pickedRow);
    if (pickedTop + vList.getItemSize(pickedRow) <= top || pickedTop >= top + vList.getViewportSize()) pickedRow = undefined;
  }
  watch(() => results?.queryKey, () => {
    pickedRow = undefined;
  });
  const currentLetter = $derived(shownLetters ? letterOfRow(shownLetters, pickedRow ?? topRow) : 0);

  function jumpToLetter(letter: IEntryLetter) {
    vList?.scrollToIndex(letter.index, {align: 'start'});
    pickedRow = letter.index;
    pickedFromOldLetters = !letters || letters.results === results ? undefined : {letter, letters: letters.letters};
    follower.onUserScroll();
    void entryLoader?.loadRow(letter.index);
  }
  function focusPickedRow() {
    // the next Tab or arrow key goes on from the word that was jumped to
    focusWhenLoaded(() => tableElem?.querySelector<HTMLElement>(`[data-row="${pickedRow}"]`));
  }

  const showSelectedDirection = $derived(entryLoader?.loading && !entryLoader.error ? undefined : follower.showSelectedDirection);

  export function showSelected(): Promise<boolean> {
    return follower.showSelected();
  }

  // A change can move an entry in the sort order or in/out of the current filter,
  // so we re-query the rows on screen once rather than patch rows per entry.
  projectEventBus.onEntriesChanged(({changedEntryIds, deletedEntryIds}) => {
    if (!entryLoader) return;
    follower.onDataChange(!!selectedEntryId
      && (changedEntryIds.includes(selectedEntryId) || deletedEntryIds.includes(selectedEntryId)));
    entryLoader.refreshSoon();
    moreLoader?.refreshSoon();
  });

  // Only a comment-filtered list can change on a comment event.
  projectEventBus.onCommentsChanged(({readStatusOnly}) => {
    if (readStatusOnly) return; // or an entry would vanish while its comments are being read
    if (!entryLoader || !gridifyFilter?.includes('Comment')) return;
    // a comment can move the selected entry into or out of the results
    follower.onDataChange(true);
    entryLoader.refreshSoon();
    moreLoader?.refreshSoon();
  });

  function currentFilters() {
    return {publication, partOfSpeech, semanticDomain, sortWs: sort?.field === GLOSS_SORT ? sort.headwordWs : sort?.writingSystem};
  }
  // The create row belongs to `results`, so it uses the filters they were loaded with: the live ones at the moment they land.
  let shownFilters = $state.raw(currentFilters());
  watch(() => results, () => {
    shownFilters = currentFilters();
  });

  async function handleNewEntry(headword?: string, filters = currentFilters()) {
    const wsId = filters.sortWs ?? writingSystemService.viewVernacularNoAudio(viewService.currentView)[0]?.wsId;
    const entry = await dialogsService.createNewEntry(headword ? {text: headword, wsId} : undefined, {
      publishIn: filters.publication ? [filters.publication] : [],
    }, {
      semanticDomains: filters.semanticDomain ? [filters.semanticDomain] : [],
      partOfSpeech: filters.partOfSpeech,
    }, {allowAnother: true, opensEntry: true});
    if (!entry) return;
    onSelectEntry(entry);
  }

  // --- Stepping to the previous or next entry. Places count the entries only: the word results, then the section after them. ---
  const placeCount = $derived((results?.count ?? 0) + (moreRowsShown ? moreResults?.count ?? 0 : 0));
  /** Undefined until it is looked up, -1 when the entry is in neither part of the list. */
  const selectedPlace = $derived.by(() => {
    if (!selectedRowId || !results) return undefined;
    const wordIndex = results.indexById.get(selectedRowId);
    if ((wordIndex ?? -1) >= 0 || !moreRowsShown) return wordIndex;
    // A loaded row of the section is never looked up among the word results.
    const moreIndex = moreResults?.indexById.get(selectedRowId) ?? -1;
    return moreIndex >= 0 ? results.count + moreIndex : wordIndex;
  });
  // An edit can take the entry out of a filtered list, for example once its missing gloss is filled in.
  // Stepping then goes on from where it was: the entry now in its place is the next one.
  let lastPlace = $state.raw<{id: string, queryKey: string, place: number}>();
  watch(() => [selectedRowId, results?.queryKey, selectedPlace] as const, ([id, queryKey, place]) => {
    if (id && queryKey && place !== undefined && place >= 0) lastPlace = {id, queryKey, place};
  });
  function placeBeside(place: number | undefined, direction: 1 | -1): number | undefined {
    let beside: number;
    if (place !== undefined && place >= 0) {
      beside = place + direction;
    } else {
      if (!lastPlace || lastPlace.id !== selectedRowId || lastPlace.queryKey !== results?.queryKey) return undefined;
      beside = direction === 1 && place === -1 ? lastPlace.place : lastPlace.place + direction;
    }
    return beside >= 0 && beside < placeCount ? beside : undefined;
  }

  export function canStep(direction: 1 | -1): boolean {
    return placeBeside(selectedPlace, direction) !== undefined;
  }

  /** Where the selected entry is among the ones to step through. Undefined when it isn't one of them, or that isn't known yet. */
  export function place(): {number: number, count: number} | undefined {
    if (selectedPlace === undefined || selectedPlace < 0) return undefined;
    return {number: selectedPlace + 1, count: placeCount};
  }

  /** How many entries there are to step through. */
  export function stepCount(): number {
    return placeCount;
  }

  let destroyed = false;
  onDestroy(() => destroyed = true);
  async function stepOnce(direction: 1 | -1): Promise<void> {
    const startId = selectedRowId;
    // The user went somewhere else during a lookup. On a phone the list is on screen only once the word was closed.
    const abandoned = () => destroyed || selectedRowId !== startId || (IsMobile.value && !!tableElem?.checkVisibility());
    // A refresh during a lookup makes its answer meaningless, so ask again on the new results.
    for (let attempt = 0; attempt < 10; attempt++) {
      const from = results;
      if (!entryLoader || !from || !selectedRowId) return;
      const row = await rowIndexOf(entryLoader, selectedRowId);
      if (abandoned()) return;
      if (from !== results) continue;
      const place = placeBeside(row < from.count ? row : row - moreStart + from.count, direction);
      if (place === undefined) return;
      const [loader, index] = place < from.count ? [entryLoader, place] : [moreLoader, place - from.count];
      const entry = await loader?.getOrLoadEntryByIndex(index);
      if (abandoned()) return;
      if (from !== results) continue;
      if (entry) selectRow(entry, loader?.results, index, true);
      return;
    }
  }
  // One after the other, so pressing the button three times goes three entries on.
  let stepping = Promise.resolve();
  export function step(direction: 1 | -1): Promise<void> {
    return stepping = stepping.then(() => stepOnce(direction)).catch((error: unknown) => {
      AppNotification.error($t`Failed to load entries`, error instanceof Error ? error.message : undefined);
    });
  }

  /** Up and down move between the rows, so a long list doesn't take a Tab per row. Enter opens the row, as before. */
  function onListKeydown(event: KeyboardEvent) {
    const fromLabel = (event.target as Element).matches('[data-more-label]');
    if (event.key !== 'ArrowDown' && event.key !== 'ArrowUp' && !(fromLabel && event.key === 'Tab')) return;
    if (event.altKey || event.ctrlKey || event.metaKey || event.shiftKey || event.defaultPrevented) return;
    if (fromLabel) {
      if (event.key === 'ArrowUp' ? focusRowAboveLabel() : focusMoreRow()) event.preventDefault();
      return;
    }
    // The list itself has the focus when no row could take it, because they were still loading
    if (event.target === tableElem) {
      if (focusRow()) event.preventDefault();
      return;
    }
    const rows = [...tableElem?.querySelectorAll<HTMLElement>('[role="row"]:not([data-skeleton]), [data-more-label] button') ?? []];
    const current = rows.findIndex(row => row === event.target);
    if (current < 0) return;
    event.preventDefault();
    rows[current + (event.key === 'ArrowDown' ? 1 : -1)]?.focus();
  }

  /**
   * After the open word was reviewed: the word after it, or else the first one still in the list.
   * The last one stays open, with its state and the way to undo it.
   */
  export async function stepToNextToReview(): Promise<void> {
    const doneId = selectedEntryId;
    // In gloss order a word has a row for each of its meanings
    while (selectedEntryId === doneId && canStep(1)) {
      const before = selectedRowId;
      await step(1);
      if (selectedRowId === before) break;
    }
    if (selectedEntryId !== doneId) return;
    await Promise.all([entryLoader?.retry(), moreRowsShown ? moreLoader?.retry() : undefined]);
    const loader = entryLoader?.results?.count || !moreRowsShown ? entryLoader : moreLoader;
    const first = await loader?.getOrLoadEntryByIndex(0);
    if (!destroyed && first && first.id !== doneId && selectedEntryId === doneId) selectRow(first, loader?.results, 0);
  }

  function focusRowAboveLabel(): boolean {
    const row = [...tableElem?.querySelectorAll<HTMLElement>('[role="row"]:not([data-skeleton], [data-more-row] *)') ?? []].at(-1);
    row?.focus();
    return !!row && row === document.activeElement;
  }

  /** The first result from definitions and examples: showing those moves the focus to the label above them. */
  function focusMoreRow(): boolean {
    const row = tableElem?.querySelector<HTMLElement>('[data-more-row] [role="row"]:not([data-skeleton])');
    row?.focus();
    return !!row && row === document.activeElement;
  }

  // The rows are one Tab stop: a long list would take a Tab per row, and none would ever reach the word beside it.
  // The list is the stop and hands the focus to a row, because which rows exist changes as it scrolls.
  function onListFocus() {
    if (tableElem?.matches(':focus-visible')) focusRow();
  }
  function onListTab(event: KeyboardEvent) {
    if (event.key !== 'Tab' || !event.shiftKey || !tableElem || event.target === tableElem) return;
    tableElem.tabIndex = -1; // until the focus is gone, or it would hand it back
  }
  function onListFocusOut() {
    if (tableElem) tableElem.tabIndex = 0;
  }

  // A word that is deleted takes the focus with its row. The word that comes in its place gets it, so the next key goes on from there.
  watch.pre(() => results, (_, before) => {
    const row = document.activeElement;
    if (!(row instanceof HTMLElement) || !row.dataset.row || !tableElem?.contains(row)) return;
    const index = Number(row.dataset.row);
    const id = before?.rowIds.get(index);
    if (!id || results?.indexById.has(id)) return;
    void tick().then(() => {
      if (document.activeElement !== document.body || !results?.count) return;
      const place = Math.min(index, results.count - 1);
      focusWhenLoaded(() => tableElem?.querySelector<HTMLElement>(`[data-row="${place}"]`));
    });
  });

  /** The open word, or else the first row in sight */
  function focusRow(): boolean {
    const rows = [...tableElem?.querySelectorAll<HTMLElement>('[role="row"]:not([data-skeleton])') ?? []];
    const top = tableElem?.getBoundingClientRect().top ?? 0;
    const row = rows.find(row => row.ariaSelected === 'true') ?? rows.find(row => row.getBoundingClientRect().top >= top);
    row?.focus();
    return !!row && row === document.activeElement;
  }

  // The list hides new rows until it has measured them, and a hidden row can't take the focus.
  function enterFirstRow(from: Element, framesLeft = 30) {
    if (enterFrom !== from) return;
    if (document.activeElement !== from) enterFrom = undefined;
    else if (focusRow()) {
      enterFrom = undefined;
      if (openEntered) (document.activeElement as HTMLElement).click();
    } else if (framesLeft) requestAnimationFrame(() => enterFirstRow(from, framesLeft - 1));
  }

  // Down in the search box, perhaps before the results are in
  let enterFrom = $state.raw<Element>();
  let openEntered = false;
  export function enter(from: Element): void {
    enterFrom = from;
    openEntered = false;
  }
  /** Enter that comes before the row has the focus opens it all the same. Returns whether a row is awaited. */
  export function openOnceEntered(): boolean {
    openEntered = !!enterFrom;
    return openEntered;
  }
  watch(() => search, () => { enterFrom = undefined; });
  const upToDate = $derived(!!entryLoader && !entryLoader.querying && results?.query.search === (search ?? ''));
  watch(() => [enterFrom, upToDate, results] as const, ([from]) => {
    if (!from || !upToDate) return;
    void tick().then(() => enterFirstRow(from));
  });

  export async function selectNextEntry(): Promise<IEntry | undefined> {
    const next = await entryLoader?.getNextEntry(selectedEntryId);
    if (next) onSelectEntry(next);
    return next;
  }
</script>

{#snippet newEntryFromSearchRow(index: number)}
  <!-- The result that isn't there yet: shaped like a row (headword, then a line under it), dashed and a size smaller. -->
  <ListItem tabindex={-1} aria-rowindex={index + 1}
    class="mb-2 py-2.5 ps-5 bg-transparent shadow-none hover:shadow-none border-[1.5px] border-dashed border-muted-foreground/45 border-l-[1.5px] border-l-muted-foreground/45"
    onclick={() => handleNewEntry(shownSearch, shownFilters)}>
    {#snippet icon()}
      <Icon icon="i-mdi-plus" class="size-6 text-primary/80" />
    {/snippet}
    <span class="min-w-0 font-medium text-xl wrap-break-word">{shownSearch.trim()}</span>
    <span class="text-sm text-muted-foreground">{$t`Add to dictionary`}</span>
  </ListItem>
{/snippet}

{#snippet moreFieldsContent()}
  <!-- Busy for longer than a blink, the icon gives way to a spinner. Both stay in place, so nothing moves. -->
  <span class="relative w-6 h-5 shrink-0 flex justify-center text-muted-foreground" aria-hidden="true">
    <Icon icon="i-mdi-text-search" class={cn('size-5', moreBusy && 'late-out')} />
    {#if moreBusy}<Icon icon="i-mdi-loading" class="size-5 absolute animate-spin late-in" />{/if}
  </span>
  <span class="min-w-0 grow flex flex-col">
    <span class="text-sm font-medium" role={moreMissing ? 'alert' : undefined}>{moreTitle}</span>
    {#if moreFailed && !moreMissing}
      <span class="text-xs text-muted-foreground" role="alert">{$t`Couldn't load more results`}</span>
    {:else if moreFields || shownMoreCount !== undefined}<span class="text-xs text-muted-foreground">{moreSource}</span>{/if}
  </span>
{/snippet}

{#snippet moreFieldsLabel()}
  <!-- Under the separator, one row with one layout: icon, then two lines. Offered, it is a button in an outline.
       Pressed (or with the filters popup's box ticked), the outline and the chevron go and the rest stays where
       it is, as the label of the rows under it. The label does nothing, so it has no hover. -->
  <div class={cn('mt-1 mb-1 border-t pt-3', moreFieldsMode === 'on' && moreFirstLoad && 'late-in')}>
    <h3 data-more-label tabindex="-1" aria-busy={moreBusy}
      class={cn('rounded-md border outline-hidden transition-[background-color,border-color,box-shadow] duration-200',
        moreFields ? 'border-transparent' : 'border-input bg-background shadow-xs dark:bg-input/30')}>
      {#if moreFields}
        <div class="min-h-[54px] ps-5 pe-3 py-2 flex items-center gap-4">
          {@render moreFieldsContent()}
          {#if moreFailed}
            <Button class="shrink-0" variant="outline" size="sm" icon="i-mdi-refresh" loading={moreRetrying} onclick={retryMore}>
              {$t`Try again`}
            </Button>
          {/if}
        </div>
      {:else}
        <button type="button" onclick={showMoreFields}
          class={cn('group w-full min-h-[54px] ps-5 pe-3 py-2 flex items-center gap-4 rounded-[5px] text-start font-[inherit] transition-colors',
            'outline-hidden focus-visible:ring-[3px] focus-visible:ring-ring/50',
            'hover:bg-accent active:bg-accent/70 dark:hover:bg-input/50')}>
          {@render moreFieldsContent()}
          <Icon icon="i-mdi-chevron-down" class="size-5 shrink-0 text-muted-foreground group-hover:text-foreground" />
        </button>
      {/if}
    </h3>
  </div>
{/snippet}

{#snippet emptyState(className: string)}
  <EntriesListEmptyState
    class={className}
    {emptyDictionary}
    showDiacriticsHint={shownMatchDiacritics && !!shownSearch}
    onIgnoreDiacritics={() => matchDiacritics = false}
    filtersActive={filtersActive && !knownHidden?.nothingAtAll}
    {hiddenCount}
    {onClearFilters}
    {onShowAll}>
    {#if emptyDictionary}
      <Button class="mt-4" icon="i-mdi-plus" onclick={() => handleNewEntry()}>{pt($t`New entry`, $t`New word`, viewService.currentView)}</Button>
    {/if}
  </EntriesListEmptyState>
{/snippet}

<FabContainer class="max-w-[calc(100%-2rem)] md:max-w-[calc(100%-3rem)]">
  <DevContent>
    <Button
      icon={entryLoader?.loading ? 'i-mdi-loading' : 'i-mdi-refresh'}
      variant="outline"
      iconProps={{ class: cn(entryLoader?.loading && 'animate-spin') }}
      size="icon"
      onclick={() => entryLoader?.refreshSoon()}
    />
  </DevContent>
  {#if showSelectedDirection}
    <ShowSelectedButton
      direction={showSelectedDirection}
      onShow={showSelected}
      findSelectedRow={() => tableElem?.querySelector<HTMLElement>('[role="row"][aria-selected="true"]')} />
  {/if}
  {#if showLetterFinder}
    <LetterFinder bind:open={letterFinderOpen}
                  letters={shownLetters ?? []}
                  old={letters?.results !== results}
                  current={currentLetter}
                  writingSystem={shownSortWs}
                  onJump={jumpToLetter}
                  onJumped={focusPickedRow} />
  {/if}
  {#if !disableNewEntry}
    <PrimaryNewEntryButton onclick={() => handleNewEntry()} shortForm />
  {/if}
</FabContainer>

<p class="sr-only" role="status">{resultsAnnouncement}</p>
<!-- With no results, the empty state says what is hidden, right where the user looks. -->
{#if saysWhatIsHidden && results?.count && (shownSearch.trim() || filtersActive || hiddenCount)}
  <p class="mb-2 mx-0.5 px-1 flex flex-wrap items-baseline gap-x-1 text-xs text-muted-foreground" data-testid="results-line">
    <span>{glossOrder
      ? pt($plural(results.count, {one: '# sense', other: '# senses'}), $plural(results.count, {one: '# meaning', other: '# meanings'}), viewService.currentView)
      : pt($plural(results.count, {one: '# entry', other: '# entries'}), $plural(results.count, {one: '# word', other: '# words'}), viewService.currentView)}</span>
    {#if hiddenCount && onClearFilters && onShowAll}
      <span aria-hidden="true">·</span>
      <HiddenByFilter {hiddenCount} {filtersActive} {onClearFilters} {onShowAll} />
    {/if}
  </p>
{/if}
<!-- The keys come from the rows, which are buttons. Only the rows in sight exist, so the grid says how many there are. -->
<div class="flex-1 h-full relative flex flex-col" role="grid" aria-rowcount={results ? rowCount : undefined} aria-label={pt($t`Entries`, $t`Words`, viewService.currentView)} aria-busy={!entryLoader || (entryLoader.loading && !entryLoader.error)} bind:this={tableElem}
  tabindex="0" onfocus={onListFocus} onfocusout={onListFocusOut} onkeydown={(event) => { onListKeydown(event); onListTab(event); }}>
  {#if progressBar.visible}
    <div class="absolute inset-x-0 top-0 z-10 h-0.5 overflow-hidden bg-primary/20" role="progressbar" aria-label={$t`Loading...`}>
      <div class="h-full w-2/5 bg-primary animate-indeterminate-bar motion-reduce:animate-none"></div>
    </div>
  {/if}
  {#if entryLoader?.error && !results}
    <div class="flex flex-col items-center justify-center h-full gap-4 px-4">
      <div class="flex items-center gap-2 text-muted-foreground">
        <Icon icon="i-mdi-alert-circle-outline" />
        <p>{$t`Failed to load entries`}</p>
      </div>
      <Button variant="outline" icon="i-mdi-refresh" loading={retrying} onclick={retry}>
        {$t`Try again`}
      </Button>
    </div>
  {:else}
    {#if failedQuery || failedRefresh}
      <div class="flex flex-wrap items-center gap-x-2 gap-y-1 mb-2 mx-0.5 md:mr-3 rounded-md border bg-muted/50 px-3 py-2 text-sm text-muted-foreground"
           role={failedQuery ? 'alert' : 'status'}>
        <Icon icon="i-mdi-alert-circle-outline" class="shrink-0" />
        <p class="flex-1 min-w-40">
          {#if failedQuery}
            {$t`Couldn't load results for this search. Showing the previous results.`}
          {:else}
            {pt($t`Couldn't refresh the list. Some entries may be missing or out of date.`, $t`Couldn't refresh the list. Some words may be missing or out of date.`, viewService.currentView)}
          {/if}
        </p>
        <Button class="ms-auto" variant="outline" size="sm" icon="i-mdi-refresh" loading={retrying} onclick={retry}>
          {$t`Try again`}
        </Button>
      </div>
    {/if}
    <div class={cn('flex-1 min-h-0 transition-opacity', dimResults && 'opacity-60')}>
      {#if results?.count === 0 && !emptySearch}
        <div class="flex items-center justify-center h-full px-4">
          {@render emptyState('text-center')}
        </div>
      {/if}

      <VList bind:this={vList}
            data={rowIndexes}
            getKey={rowKey}
            tabindex={-1}
            class={cn('h-full p-0.5 md:pr-3 after:h-24 after:block', showLetterFinder && 'after:h-40 md:after:h-24')}
            onscroll={onListMoved}
            onresize={onListMoved}
            onscrollend={() => follower.onScrollEnd()}
            itemSize={ROW_PX}
            bufferSize={BUFFER_PX}>
        {#snippet children(index: number)}
          {@const entry = results?.entries.get(index)}
          {@const extraRow = extraRowAt(index)}
          {#if results?.noGlossFrom === index}
            <!-- In the row, so that rows and their indexes stay the same as the backend's. -->
            <h3 class="px-1 pt-3 pb-2 text-sm font-medium text-muted-foreground" data-testid="no-gloss-heading">
              {$t`Without a gloss (${glossLanguage})`}
            </h3>
          {/if}
          {#if extraRow === 'empty'}
            {@render emptyState('ps-5 pe-4 pt-3 pb-2')}
          {:else if extraRow === 'create'}
            {@render newEntryFromSearchRow(index)}
          {:else if extraRow === 'more-label'}
            {@render moreFieldsLabel()}
          {:else if results && index >= moreStart}
            {@const moreEntry = moreResults?.entries.get(index - moreStart)}
            {#if moreEntry}
              <!-- Rows of an earlier search stay until the new ones are in, dimmed once that takes longer than a blink. -->
              <div class={cn('pb-2', morePending && 'late-dim')} data-more-row>
                <EntryMenu entry={moreEntry} contextMenu>
                  <EntryRow entry={moreEntry}
                            aria-rowindex={index + 1}
                            review={reviewSigns.of(moreEntry.id)}
                            selected={isSelected(moreEntry, moreResults, index - moreStart)}
                            onclick={() => selectRow(moreEntry, moreResults, index - moreStart)}
                            senseId={senseIdOf(moreResults, index - moreStart)}
                            {...rowProps}
                            searchMatch={{query: shownSearch, matchDiacritics: shownMatchDiacritics}}
                            {@attach highlightSearchMatches(shownSearch, {matchDiacritics: shownMatchDiacritics})}/>
                </EntryMenu>
              </div>
            {:else}
              <div class={cn('pb-2', moreFirstLoad && 'late-in')} data-more-row>
                <EntryRow skeleton={true} {@attach loadIfMoreRowStays(index - moreStart)}/>
              </div>
            {/if}
          {:else if entry}
            <EntryMenu {entry} contextMenu>
              <EntryRow {entry}
                        data-row={index}
                        aria-rowindex={index + 1}
                        review={reviewSigns.of(entry.id)}
                        class="mb-2"
                        selected={isSelected(entry, results, index)}
                        onclick={() => selectRow(entry, results, index)}
                        senseId={senseIdOf(results, index)}
                        {...rowProps}
                        searchMatch={{query: shownSearch, matchDiacritics: shownMatchDiacritics}}
                        {@attach highlightSearchMatches(shownSearch, {matchDiacritics: shownMatchDiacritics})}/>
            </EntryMenu>
          {:else}
            <EntryRow class="mb-2" skeleton={true} {@attach loadIfRowStays(index)}/>
          {/if}
        {/snippet}
      </VList>
    </div>
  {/if}
</div>

<style>
  /* Loading states that only show when loading is slow (250ms): a fast answer changes nothing on the way. */
  :global(.late-in) {
    animation: late-in 150ms 250ms both;
  }
  :global(.late-out) {
    animation: late-out 150ms 250ms both;
  }
  :global(.late-dim) {
    animation: late-dim 150ms 250ms both;
  }
  @keyframes -global-late-in {
    from {
      opacity: 0;
    }
  }
  @keyframes -global-late-out {
    to {
      opacity: 0;
    }
  }
  @keyframes -global-late-dim {
    to {
      opacity: 0.45;
    }
  }
</style>
