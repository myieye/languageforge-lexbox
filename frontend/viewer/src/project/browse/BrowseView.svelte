<script lang="ts">
  import {focusWhenLoaded} from '$lib/utils/focus-when-loaded';
  import Hotkey from '$lib/components/hotkey/hotkey.svelte';
  import MasterDetailView from '$lib/components/master-detail/MasterDetailView.svelte';
  import {IsMobile} from '$lib/hooks/is-mobile.svelte';
  import EntryView from './EntryView.svelte';
  import ActiveFilters from './ActiveFilters.svelte';
  import SearchFilter, {type SearchMoreFieldsMode} from './SearchFilter.svelte';
  import SpecialLetterRow from '$lib/special-letters/SpecialLetterRow.svelte';
  import EntriesList from './EntriesList.svelte';
  import StartViewCard from './StartViewCard.svelte';
  import {t} from 'svelte-i18n-lingui';
  import SidebarPrimaryAction from '../SidebarPrimaryAction.svelte';
  import {useDialogsService} from '$lib/services/dialogs-service';
  import {useFeatures} from '$lib/services/feature-service';
  import PrimaryNewEntryButton from '../PrimaryNewEntryButton.svelte';
  import {BrowseParam} from '$lib/utils/search-params';
  import {pt} from '$lib/views/view-text';
  import {useViewService} from '$lib/views/view-service.svelte';
  import {SortField} from '$lib/dotnet-types';
  import SortMenu from './sort/SortMenu.svelte';
  import SortWritingSystemMenu from './sort/SortWritingSystemMenu.svelte';
  import {GLOSS_SORT, type SortConfig} from './sort/options';
  import {parseRowId, rowIdOf} from './row-id';
  import {useProjectContext} from '$project/project-context.svelte';
  import type {EntryListViewMode} from './EntryListViewOptions.svelte';
  import EntryListViewOptions from './EntryListViewOptions.svelte';
  import {useProjectStorage} from '$lib/storage/project-storage.svelte';
  import ViewErrorBoundary from '$lib/layout/ViewErrorBoundary.svelte';
  import UnreadCommentBadge from '$project/browse/filter/UnreadCommentBadge.svelte';
  import UnreadCommentBar from '$project/browse/filter/UnreadCommentBar.svelte';
  import {useUnreadCommentCount} from '$project/browse/filter/unread-comment-count.svelte';
  import {usePlatformFeaturesService} from '$lib/services/platform-features-service';
  import {QueryParamStateBool} from '$lib/utils/url.svelte';
  import {watch} from 'runed';
  import {untrack} from 'svelte';
  import {useCustomFieldService, useWritingSystemService, type WritingSystemSelection} from '$project/data';
  import {isCustomFieldId} from '$lib/views/custom-fields';
  import {useBrowseState} from './browse-state.svelte';
  import {useProjectEventBus} from '$lib/services/event-bus';
  import ToReviewBadge from '$project/review/ToReviewBadge.svelte';
  import {useReviewsInUse} from '$project/review/reviews-in-use.svelte';
  import {clearedFilters, hasUserFilters, noFilters, toGridifyFilter} from './list-query';

  const projectContext = useProjectContext();
  const viewService = useViewService();
  const writingSystemService = useWritingSystemService();
  const customFieldService = useCustomFieldService();
  const dialogsService = useDialogsService();
  const features = useFeatures();
  const eventBus = useProjectEventBus();
  const projectStorage = useProjectStorage();
  const entryListViewMode = projectStorage.entryListViewMode;
  const matchDiacriticsStorage = projectStorage.searchMatchDiacritics;
  const matchDiacritics = $derived(matchDiacriticsStorage.current === 'true');
  function setMatchDiacritics(value: boolean) {
    void matchDiacriticsStorage.set(value ? 'true' : '');
  }
  // 'on' is the user's own choice and is remembered. 'auto' comes from the list's "more results" button
  // and lasts until the search box is emptied.
  const moreFieldsStorage = projectStorage.searchMoreFields;
  const browseState = useBrowseState();
  const query = $derived(browseState.query);
  const moreFieldsMode = $derived<SearchMoreFieldsMode>(moreFieldsStorage.current === 'true' ? 'on' : query.moreFields ? 'auto' : 'off');
  function setMoreFieldsMode(mode: SearchMoreFieldsMode) {
    query.moreFields = mode === 'auto';
    void moreFieldsStorage.set(mode === 'on' ? 'true' : '');
  }
  $effect(() => browseState.save());

  const filterContext = $derived({
    base: viewService.currentView.base,
    matchDiacritics,
    wsIds: (selection: WritingSystemSelection) => writingSystemService.pickWritingSystems(selection).map(ws => ws.wsId),
    customFields: customFieldService.searchable,
  });
  const filtersReady = $derived(browseState.filtersReady && (!isCustomFieldId(query.filters.field) || customFieldService.settled));
  // Without this, text typed for a field that was deleted in FieldWorks would silently filter nothing
  const customFieldGone = $derived(isCustomFieldId(query.filters.field) && customFieldService.settled
    && !customFieldService.searchable.some(({fieldId}) => fieldId === query.filters.field));
  watch(() => customFieldGone, gone => {
    const {field, fieldOp, fieldText} = noFilters();
    if (gone) Object.assign(query.filters, {field, fieldOp, fieldText});
  });
  const gridifyFilter = $derived(toGridifyFilter(query.filters, filterContext));
  const filtersActive = $derived(hasUserFilters(query.filters, filterContext));
  const clearedGridifyFilter = $derived(toGridifyFilter(clearedFilters(query.filters), filterContext));
  function showAll() {
    query.filters.morphTypes = {base: viewService.currentView.base, filter: 'all'};
  }

  const unreadCommentCount = useUnreadCommentCount();
  const platform = usePlatformFeaturesService();
  let listHeader = $state<HTMLElement>();
  let viewOptions = $state<HTMLElement>();
  // Same history strategy as the master-detail open state: on mobile the comments take
  // half the screen, so back should close them rather than leave the view. Nothing else
  // pushes for them now that the panel is a pane rather than a drawer.
  const commentsOpen = new QueryParamStateBool({
    key: BrowseParam.CommentsOpen,
    allowBack: IsMobile.value,
    replaceOnDefaultValue: IsMobile.value,
  }, false);
  // The user's pick is kept, but only applies while the current view shows that writing system.
  const effectiveSortWs = $derived.by(() => {
    const viewWritingSystems = writingSystemService.viewVernacularNoAudio(viewService.currentView);
    return viewWritingSystems.find(ws => ws.wsId === query.sortWs)?.wsId ?? viewWritingSystems[0]?.wsId;
  });
  const autoSortField = $derived(query.search ? SortField.SearchRelevance : SortField.Headword);
  const glossOrder = $derived(query.sort?.field === GLOSS_SORT);
  const glossWritingSystems = $derived(writingSystemService.viewAnalysisNoAudio(viewService.currentView));
  const effectiveGlossWs = $derived((glossWritingSystems.find(ws => ws.wsId === query.glossWs) ?? glossWritingSystems[0])?.wsId);
  const sort = $derived<SortConfig>({
    ...query.sort ?? {field: autoSortField, dir: 'asc'},
    ...glossOrder ? {writingSystem: effectiveGlossWs, headwordWs: effectiveSortWs} : {writingSystem: effectiveSortWs},
  });
  const entryMode: EntryListViewMode = $derived(entryListViewMode.current === 'preview' ? 'preview' : 'simple');

  watch(() => !query.search.trim(), (cleared) => {
    if (cleared) query.moreFields = false;
  });

  // Turning the filter on means the comments are what the user came for, so open the
  // sidebar once. Deliberately only on the transition, so closing it stays closed.
  const unreadComments = $derived(query.filters.comments === 'unread');
  function setUnreadComments(on: boolean) {
    query.filters.comments = on ? 'unread' : undefined;
  }
  watch(() => unreadComments, filterOn => {
    if (filterOn) commentsOpen.current = true;
  }, {lazy: true});

  async function newEntry() {
    const {publication, semanticDomain, partOfSpeech} = query.filters;
    const entry = await dialogsService.createNewEntry(undefined, {
      publishIn: publication ? [publication] : [],
    }, {
      semanticDomains: semanticDomain ? [semanticDomain] : undefined,
      partOfSpeech,
    }, {allowAnother: true, opensEntry: true});
    if (!entry) return;
    // Opens it on a phone too when it was the last one: a meaning can be added to an existing word
    masterDetailView?.select(entry.id);
  }

  // The button that had the focus is gone, unless the user moved on. Not on touch, where focusing the search opens the keyboard.
  function focusSearch() {
    if (document.activeElement !== document.body) return;
    if (platform.features.hasHardwareKeyboard) listHeader?.querySelector('input')?.focus();
  }

  let masterDetailView: MasterDetailView | undefined = $state();
  let entriesList: EntriesList | undefined = $state();
  let searchFilter = $state<SearchFilter>();

  // The word may have been deleted while another page was open. Read before MasterDetailView changes it.
  // One that the URL asks for stays selected: EntryView offers to restore it.
  const idInUrl = new URLSearchParams(location.search).get(BrowseParam.EntryId);
  const restoredId = untrack(() => browseState.selectedId === idInUrl ? '' : browseState.selectedId);
  // After a reload the view is on screen before the project is open.
  watch(() => projectContext.maybeApi, api => {
    if (!api) return;
    void browseState.lookUpFilters(api);
    if (!restoredId) return;
    void api.getEntry(parseRowId(restoredId).entryId).then(entry => {
      if (!entry && browseState.selectedId === restoredId) browseState.selectedId = '';
    });
  });

  /** The word that Next or Previous went to last */
  let steppedTo = $state<string>();
  const step = {
    to: (direction: 1 | -1) => {
      // On a phone, Back would close the comments and bring back the word they were opened for.
      if (IsMobile.value && step.can(direction)) commentsOpen.current = false;
      void entriesList?.step(direction);
    },
    can: (direction: 1 | -1) => !!entriesList?.canStep(direction),
    place: () => entriesList?.place(),
    reached: (id: string) => steppedTo === id,
  };

  const reviewsInUse = useReviewsInUse();
  const needsReview = $derived(!!features.reviews && !!query.filters.needsReview);
  watch(() => features.reviews && projectContext.maybeApi, api => {
    if (api) void reviewsInUse.check(api);
  });
  // A mark can come with a sync
  eventBus.onEntriesChanged(() => {
    if (features.reviews && projectContext.maybeApi) void reviewsInUse.check(projectContext.maybeApi);
  });
  const reviewing = {
    next: () => void entriesList?.stepToNextToReview(),
    open: (entryId: string) => browseState.selectedId = entryId,
    get left() { return entriesList?.stepCount(); },
  };

  async function onClose() {
    // Selected id is preserved by MasterDetailView so we can scroll back to it.
    await entriesList?.showSelected();
    focusWhenLoaded(() => document.querySelector<HTMLElement>('[role="grid"] [role="row"][aria-selected="true"]'));
  }
</script>
<Hotkey key="e" disabled={!features.write || !viewService.ready} onHotkey={() => void newEntry()} />
<Hotkey key="PageUp" modifier="alt" onHotkey={() => step.to(-1)} />
<Hotkey key="PageDown" modifier="alt" onHotkey={() => step.to(1)} />
<SidebarPrimaryAction>
  {#snippet children(isOpen: boolean)}
    <PrimaryNewEntryButton active={!IsMobile.value && isOpen} onclick={newEntry}/>
  {/snippet}
</SidebarPrimaryAction>
<ViewErrorBoundary class="flex flex-col h-full" title={$t`Browse view failed`}>
  <MasterDetailView
    bind:this={masterDetailView}
    idParam={BrowseParam.EntryId}
    openParam={BrowseParam.EntryOpen}
    bind:selectedId={browseState.selectedId}
    onClose={onClose}
  >
    {#snippet master({selectedId: masterSelectedId, select})}
      {@const selected = parseRowId(masterSelectedId)}
      <div class="flex flex-col h-full">
        <!-- relative: the button for a new word stays above the row of letters -->
        <div class="relative flex min-h-0 flex-1 flex-col p-2 md:p-4 md:pr-0">
          <div class="md:mr-3" bind:this={listHeader}>
            <SearchFilter bind:this={searchFilter} onArrowDown={(from) => entriesList?.enter(from)} onEnter={() => !!entriesList?.openOnceEntered()} {filtersActive} bind:matchDiacritics={() => matchDiacritics, setMatchDiacritics} bind:moreFieldsMode={() => moreFieldsMode, setMoreFieldsMode} />
            <!-- The view options keep their corner when the rest needs a second line -->
            <div class="my-2 flex items-start gap-2">
              <div class="flex min-w-0 flex-1 flex-wrap items-center gap-2">
                <SortMenu bind:choice={query.sort} autoField={autoSortField} />
                {#if glossOrder}
                  <SortWritingSystemMenu writingSystems={glossWritingSystems} bind:value={() => effectiveGlossWs, (v) => query.glossWs = v} />
                {:else}
                  <SortWritingSystemMenu writingSystems={writingSystemService.viewVernacularNoAudio(viewService.currentView)} bind:value={() => effectiveSortWs, (v) => query.sortWs = v} />
                {/if}
                {#if features.comments}
                  <UnreadCommentBadge count={unreadCommentCount.current} bind:unreadComments={() => unreadComments, setUnreadComments}/>
                {/if}
                {#if features.reviews && (reviewsInUse.current || needsReview)}
                  <ToReviewBadge bind:pressed={() => needsReview, (on) => query.filters.needsReview = on || undefined}
                    search={query.search} {gridifyFilter} {matchDiacritics} />
                {/if}
              </div>
              <div class="shrink-0" bind:this={viewOptions}>
                <EntryListViewOptions showListMode={!glossOrder} bind:entryMode={() => entryMode, (v) => void entryListViewMode.set(v)} />
              </div>
            </div>
            {#if features.comments}
              <UnreadCommentBar count={unreadCommentCount.current} bind:unreadComments={() => unreadComments, setUnreadComments} onMarkedRead={focusSearch} />
            {/if}
            {#if filtersReady}
              <ActiveFilters onAllRemoved={() => searchFilter?.focusFiltersToggle()} />
            {/if}
          </div>
          {#if !query.search}
            <StartViewCard class="mb-3 md:mr-3" returnFocus={() => viewOptions?.querySelector('button')?.focus()} />
          {/if}
          {#if filtersReady}
            <EntriesList bind:this={entriesList}
                         search={query.search}
                         selectedEntryId={selected.entryId}
                         selectedSenseId={selected.senseId}
                         {sort}
                         {gridifyFilter}
                         {needsReview}
                         bind:matchDiacritics={() => matchDiacritics, setMatchDiacritics}
                         bind:moreFieldsMode={() => moreFieldsMode, setMoreFieldsMode}
                         publication={query.filters.publication}
                         partOfSpeech={query.filters.partOfSpeech}
                         semanticDomain={query.filters.semanticDomain}
                         {filtersActive}
                         {clearedGridifyFilter}
                         onClearFilters={() => query.filters = clearedFilters(query.filters)}
                         onShowAll={showAll}
                         letterFinder
                         onSelectEntry={(e, senseId, stepped) => { steppedTo = stepped ? e?.id : undefined; select(e ? rowIdOf(e.id, senseId) : ''); }}
                         previewDictionary={entryMode === 'preview'}/>
          {/if}
        </div>
        <SpecialLetterRow class="mx-2 md:mr-3 md:ml-4" />
      </div>
    {/snippet}
    {#snippet detail({selectedId: detailSelectedId, close, showClose})}
      {@const selected = parseRowId(detailSelectedId)}
      {#if projectContext.maybeApi && viewService.ready}
        <div class="md:p-4 md:pl-4 h-full">
          <EntryView
            entryId={selected.entryId}
            senseId={selected.senseId}
            onClose={close}
            {showClose}
            step={entriesList && step}
            reviewing={needsReview ? reviewing : undefined}
            bind:showComments={() => commentsOpen.current, (v) => commentsOpen.current = v}
          />
        </div>
      {/if}
    {/snippet}
    {#snippet empty()}
      <div class="flex items-center justify-center h-full text-muted-foreground text-center m-2">
        {#if viewService.ready}<p>{$t`Select ${pt($t`an entry`, $t`a word`, viewService.currentView)} to view details`}</p>{/if}
      </div>
    {/snippet}
  </MasterDetailView>
</ViewErrorBoundary>
