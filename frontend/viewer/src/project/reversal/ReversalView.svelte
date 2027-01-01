<script lang="ts">
  import {Button, XButton} from '$lib/components/ui/button';
  import Hotkey from '$lib/components/hotkey/hotkey.svelte';
  import {ComposableInput} from '$lib/components/ui/input';
  import MasterDetailView from '$lib/components/master-detail/MasterDetailView.svelte';
  import ResponsivePopup from '$lib/components/responsive-popup/responsive-popup.svelte';
  import * as ResponsiveMenu from '$lib/components/responsive-menu';
  import * as Sidebar from '$lib/components/ui/sidebar';
  import {Switch} from '$lib/components/ui/switch';
  import {formatNumber} from '$lib/components/ui/format';
  import {IsMobile} from '$lib/hooks/is-mobile.svelte';
  import ViewErrorBoundary from '$lib/layout/ViewErrorBoundary.svelte';
  import {useProjectStorage} from '$lib/storage/project-storage.svelte';
  import {cn} from '$lib/utils';
  import {BrowseParam, ReversalParam} from '$lib/utils/search-params';
  import {QueryParamState, QueryParamStateBool} from '$lib/utils/url.svelte';
  import {useViewService} from '$lib/views/view-service.svelte';
  import {pt} from '$lib/views/view-text';
  import EntryView from '$project/browse/EntryView.svelte';
  import {useWritingSystemService} from '$project/data';
  import {useProjectContext} from '$project/project-context.svelte';
  import {t} from 'svelte-i18n-lingui';
  import {useRouter} from 'svelte-routing';
  import ReversalList from './ReversalList.svelte';
  import {useReversalIndexes} from './reversal-indexes';

  const uid = $props.id();
  const projectContext = useProjectContext();
  const viewService = useViewService();
  const writingSystemService = useWritingSystemService();
  const projectStorage = useProjectStorage();
  const indexesResource = useReversalIndexes();

  const urlWritingSystem = new QueryParamState({key: ReversalParam.WritingSystem});
  const urlSearch = new QueryParamState({key: ReversalParam.Search});
  const commentsOpen = new QueryParamStateBool({
    key: BrowseParam.CommentsOpen,
    allowBack: IsMobile.value,
    replaceOnDefaultValue: IsMobile.value,
  }, false);

  const indexes = $derived.by(() => {
    const analysisOrder = writingSystemService.analysis.map(ws => ws.wsId);
    // >>> 0 puts those not in the list last
    function position(wsId: string) {
      return analysisOrder.indexOf(wsId) >>> 0;
    }
    return [...indexesResource.current]
      .sort((a, b) => position(a.writingSystem) - position(b.writingSystem))
      .map(index => ({...index, name: writingSystemService.getWritingSystem(index.writingSystem)?.name || index.writingSystem}));
  });
  const ready = $derived(writingSystemService.loaded && !projectStorage.reversalWritingSystem.loading);
  const index = $derived(!ready ? undefined
    : indexes.find(i => i.writingSystem === urlWritingSystem.current)
      ?? indexes.find(i => i.writingSystem === projectStorage.reversalWritingSystem.current)
      ?? indexes[0]);

  const matchDiacritics = $derived(projectStorage.searchMatchDiacritics.current === 'true');
  function setMatchDiacritics(value: boolean) {
    void projectStorage.searchMatchDiacritics.set(value ? 'true' : '');
  }

  const {base} = useRouter();
  let masterDetail = $state<MasterDetailView>();
  let inputRef = $state<HTMLInputElement | null>(null);
  let optionsOpen = $state(false);

  function setIndex(writingSystem: string) {
    if (writingSystem === index?.writingSystem) return;
    masterDetail?.clear();
    urlWritingSystem.set(writingSystem);
    void projectStorage.reversalWritingSystem.set(writingSystem);
  }

  function href(entryId: string): string {
    const params = new URLSearchParams({
      [ReversalParam.WritingSystem]: index?.writingSystem ?? '',
      [ReversalParam.Search]: urlSearch.current,
      [BrowseParam.EntryId]: entryId,
      [BrowseParam.EntryOpen]: 'true',
    });
    return `${$base.uri}/reversal?${params.toString()}`;
  }

  function focusSearch() {
    inputRef?.focus();
    inputRef?.select();
  }

  // On a phone the word replaces the list and the link that had the focus
  function focusOnPhone(element: HTMLElement) {
    if (IsMobile.value) element.focus({preventScroll: true});
  }

  const title = $derived(pt($t`Reversal index`, $t`Meaning index`, viewService.currentView));
  const searchLabel = $derived(pt($t`Search reversal entries`, $t`Search meanings`, viewService.currentView));
</script>

<Hotkey key="f" onHotkey={focusSearch} />
<ViewErrorBoundary class="flex flex-col h-full" title={pt($t`Failed to load reversal entries`, $t`Failed to load the meaning index`, viewService.currentView)}>
  <MasterDetailView bind:this={masterDetail} idParam={BrowseParam.EntryId} openParam={BrowseParam.EntryOpen} defaultLayout={[40, 60]}>
    {#snippet master({selectedId: masterSelectedId, select})}
      <div class="flex flex-col h-full p-2 md:p-4 md:pr-0">
        <div class="flex items-center gap-2 mb-2 md:mr-3">
          <Sidebar.Trigger icon="i-mdi-menu" class="aspect-square p-0" />
          <h1 class="text-lg font-medium min-w-0 wrap-break-word">{title}</h1>
          {#if indexes.length > 1 && index}
            <ResponsiveMenu.Root>
              <ResponsiveMenu.Trigger>
                {#snippet child({props})}
                  <Button {...props} variant="secondary" size="sm" class="ms-auto max-w-1/2" icon="i-mdi-translate" aria-label={$t`Language: ${index.name}`} data-testid="reversal-language">
                    <span class="truncate"><bdi>{index.name}</bdi></span>
                  </Button>
                {/snippet}
              </ResponsiveMenu.Trigger>
              <ResponsiveMenu.Content align="end">
                {#each indexes as option (option.writingSystem)}
                  <ResponsiveMenu.Item onSelect={() => setIndex(option.writingSystem)} class={cn(option.writingSystem === index.writingSystem && 'bg-muted')}>
                    <bdi>{option.name}</bdi>
                    <span class="text-muted-foreground ms-auto text-xs">{formatNumber(option.entryCount)}</span>
                  </ResponsiveMenu.Item>
                {/each}
              </ResponsiveMenu.Content>
            </ResponsiveMenu.Root>
          {:else if index}
            <bdi class="ms-auto text-sm text-muted-foreground">{index.name}</bdi>
          {/if}
        </div>
        {#if indexesResource.loaded && !indexes.length}
          <p class="m-auto text-center text-muted-foreground" role="status">
            {pt($t`This project has no reversal entries`, $t`This project has no meaning index`, viewService.currentView)}
          </p>
        {:else}
          <div class="mb-2 md:mr-3">
            <ComposableInput
              bind:value={() => urlSearch.current, (v) => urlSearch.set(v ?? '')}
              bind:inputRef
              inputProps={{'aria-label': searchLabel, 'dir': 'auto', 'type': 'text', 'enterkeyhint': 'search'}}
              placeholder={searchLabel}
              class="px-1 items-center overflow-x-hidden h-12 md:h-10"
            >
              {#snippet after()}
                {#if urlSearch.current}
                  <XButton onclick={() => { urlSearch.set(''); inputRef?.focus(); }} class="bg-transparent" aria-label={$t`Clear`} />
                {/if}
                <ResponsivePopup bind:open={optionsOpen} title={$t`Filters`}>
                  {#snippet trigger({props})}
                    <Button {...props} variant="ghost" size={IsMobile.value ? 'icon-sm' : 'icon-xs'} icon={matchDiacritics ? 'i-mdi-filter' : 'i-mdi-filter-outline'} aria-label={$t`Toggle filters`} />
                  {/snippet}
                  <div class="flex flex-col gap-1 pt-1">
                    <Switch bind:checked={() => matchDiacritics, setMatchDiacritics} label={$t`Match diacritics exactly`} aria-describedby="{uid}-diacritics-hint" />
                    <p id="{uid}-diacritics-hint" class="ps-12 max-md:-mt-2 text-xs text-muted-foreground">{$t`When off, a, á, à and ã count as the same letter.`}</p>
                  </div>
                </ResponsivePopup>
              {/snippet}
            </ComposableInput>
          </div>
          {#if projectContext.maybeApi}
            <ReversalList
              api={projectContext.maybeApi}
              writingSystem={index?.writingSystem}
              language={indexes.length > 1 ? index?.name : undefined}
              label={index ? `${title}, ${index.name}` : title}
              search={urlSearch.current}
              bind:matchDiacritics={() => matchDiacritics, setMatchDiacritics}
              selectedEntryId={masterSelectedId}
              {href}
              onSelect={select}
            />
          {/if}
        {/if}
      </div>
    {/snippet}
    {#snippet detail({selectedId: detailSelectedId, close, showClose})}
      {#if projectContext.maybeApi}
        <div class="md:p-4 h-full outline-hidden" tabindex="-1" {@attach focusOnPhone}>
          <EntryView entryId={detailSelectedId} onClose={close} {showClose} bind:showComments={() => commentsOpen.current, (v) => commentsOpen.current = v} />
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
