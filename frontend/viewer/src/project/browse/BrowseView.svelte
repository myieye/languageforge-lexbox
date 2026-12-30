<script lang="ts">
  import Hotkey from '$lib/components/hotkey/hotkey.svelte';
  import MasterDetailView from '$lib/components/master-detail/MasterDetailView.svelte';
  import {IsMobile} from '$lib/hooks/is-mobile.svelte';
  import EntryView from './EntryView.svelte';
  import ActiveFilters from './ActiveFilters.svelte';
  import SearchFilter, {type SearchMoreFieldsMode} from './SearchFilter.svelte';
  import EntriesList from './EntriesList.svelte';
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
  import type {SortConfig} from './sort/options';
  import {useProjectContext} from '$project/project-context.svelte';
  import type {EntryListViewMode} from './EntryListViewOptions.svelte';
  import EntryListViewOptions from './EntryListViewOptions.svelte';
  import {useProjectStorage} from '$lib/storage/project-storage.svelte';
  import ViewErrorBoundary from '$lib/layout/ViewErrorBoundary.svelte';
  import UnreadCommentBadge from '$project/browse/filter/UnreadCommentBadge.svelte';
  import {QueryParamStateBool} from '$lib/utils/url.svelte';
  import {watch} from 'runed';
  import {untrack} from 'svelte';
  import {useWritingSystemService, type WritingSystemSelection} from '$project/data';
  import {useBrowseState} from './browse-state.svelte';
  import {useProjectEventBus} from '$lib/services/event-bus';
  import ToReviewBadge from '$project/review/ToReviewBadge.svelte';
  import {useReviewsInUse} from '$project/review/reviews-in-use.svelte';
  import {clearedFilters, hasUserFilters, toGridifyFilter} from './list-query';

  const projectContext = useProjectContext();
  const viewService = useViewService();
  const writingSystemService = useWritingSystemService();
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
  });
  const gridifyFilter = $derived(toGridifyFilter(query.filters, filterContext));
  const filtersActive = $derived(hasUserFilters(query.filters, filterContext));
  const clearedGridifyFilter = $derived(toGridifyFilter(clearedFilters(query.filters), filterContext));
  function showAll() {
    query.filters.morphTypes = {base: viewService.currentView.base, filter: 'all'};
  }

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
  const sort = $derived<SortConfig>({...query.sort ?? {field: autoSortField, dir: 'asc'}, writingSystem: effectiveSortWs});
  const entryMode: EntryListViewMode = $derived(entryListViewMode.current === 'preview' ? 'preview' : 'simple');

  watch(() => !query.search.trim(), (cleared) => {
    if (cleared) query.moreFields = false;
  });

  // Turning the filter on means the comments are what the user came for, so open the
  // sidebar once. Deliberately only on the transition, so closing it stays closed.
  const unreadComments = $derived(query.filters.comments === 'unread');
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
    });
    if (!entry) return;
    browseState.selectedId = entry.id;
  }

  let entriesList: EntriesList | undefined = $state();
  let searchFilter = $state<SearchFilter>();

  // The word may have been deleted while another page was open. Read before MasterDetailView changes it.
  const restoredId = untrack(() => browseState.selectedId);
  // After a reload the view is on screen before the project is open.
  watch(() => projectContext.maybeApi, api => {
    if (!api) return;
    void browseState.lookUpFilters(api);
    if (!restoredId) return;
    void api.getEntry(restoredId).then(entry => {
      if (!entry && browseState.selectedId === restoredId) browseState.selectedId = '';
    });
  });

  const step = {
    to: (direction: 1 | -1) => {
      // On a phone, Back would close the comments and bring back the word they were opened for.
      if (IsMobile.value && step.can(direction)) commentsOpen.current = false;
      void entriesList?.step(direction);
    },
    can: (direction: 1 | -1) => !!entriesList?.canStep(direction),
    place: () => entriesList?.place(),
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
  }
</script>
<Hotkey key="e" disabled={!features.write} onHotkey={() => void newEntry()} />
<Hotkey key="PageUp" modifier="alt" onHotkey={() => step.to(-1)} />
<Hotkey key="PageDown" modifier="alt" onHotkey={() => step.to(1)} />
<SidebarPrimaryAction>
  {#snippet children(isOpen: boolean)}
    <PrimaryNewEntryButton active={!IsMobile.value && isOpen} onclick={newEntry}/>
  {/snippet}
</SidebarPrimaryAction>
<ViewErrorBoundary class="flex flex-col h-full" title={$t`Browse view failed`}>
  <MasterDetailView
    idParam={BrowseParam.EntryId}
    openParam={BrowseParam.EntryOpen}
    bind:selectedId={browseState.selectedId}
    onClose={onClose}
  >
    {#snippet master({selectedId: masterSelectedId, select})}
      <div class="flex flex-col h-full p-2 md:p-4 md:pr-0">
        <div class="md:mr-3">
          <SearchFilter bind:this={searchFilter} {filtersActive} bind:matchDiacritics={() => matchDiacritics, setMatchDiacritics} bind:moreFieldsMode={() => moreFieldsMode, setMoreFieldsMode} />
          <!-- The view options keep their corner when the rest needs a second line -->
          <div class="my-2 flex items-start gap-2">
            <div class="flex min-w-0 flex-1 flex-wrap items-center gap-2">
              <SortMenu bind:choice={query.sort} autoField={autoSortField} />
              <SortWritingSystemMenu bind:value={() => effectiveSortWs, (v) => query.sortWs = v} />
              {#if features.comments}
                <UnreadCommentBadge bind:unreadComments={() => unreadComments, (on) => query.filters.comments = on ? 'unread' : undefined}/>
              {/if}
              {#if features.reviews && (reviewsInUse.current || needsReview)}
                <ToReviewBadge bind:pressed={() => needsReview, (on) => query.filters.needsReview = on || undefined}
                  search={query.search} {gridifyFilter} {matchDiacritics} />
              {/if}
            </div>
            <div class="shrink-0">
              <EntryListViewOptions bind:entryMode={() => entryMode, (v) => void entryListViewMode.set(v)} />
            </div>
          </div>
          {#if browseState.filtersReady}
            <ActiveFilters onAllRemoved={() => searchFilter?.focusFiltersToggle()} />
          {/if}
        </div>
        {#if browseState.filtersReady}
          <EntriesList bind:this={entriesList}
                       search={query.search}
                       selectedEntryId={masterSelectedId}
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
                       onSelectEntry={(e) => select(e?.id ?? '')}
                       previewDictionary={entryMode === 'preview'}/>
        {/if}
      </div>
    {/snippet}
    {#snippet detail({selectedId: detailSelectedId, close, showClose})}
      {#if projectContext.maybeApi}
        <div class="md:p-4 md:pl-4 h-full">
          <EntryView
            entryId={detailSelectedId}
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
        <p>{$t`Select ${pt($t`an entry`, $t`a word`, viewService.currentView)} to view details`}</p>
      </div>
    {/snippet}
  </MasterDetailView>
</ViewErrorBoundary>
