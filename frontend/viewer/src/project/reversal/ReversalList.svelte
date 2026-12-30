<script lang="ts">
  import {onDestroy, tick, untrack} from 'svelte';
  import type {Attachment} from 'svelte/attachments';
  import {SvelteSet} from 'svelte/reactivity';
  import {VList, type VListHandle} from 'virtua/svelte';
  import {watch} from 'runed';
  import type {IMiniLcmJsInvokable} from '$lib/dotnet-types';
  import {Button} from '$lib/components/ui/button';
  import {Icon} from '$lib/components/ui/icon';
  import {useProjectEventBus} from '$lib/services/event-bus';
  import {SyncStatus} from '$lib/dotnet-types/generated-types/LexCore/Sync/SyncStatus';
  import {useDelayedIndicator} from '$lib/utils/delayed-indicator.svelte';
  import {highlightSearchMatches} from '$lib/utils/search-highlight';
  import {useViewService} from '$lib/views/view-service.svelte';
  import {pt} from '$lib/views/view-text';
  import {cn} from '$lib/utils';
  import {plural, t} from 'svelte-i18n-lingui';
  import ReversalItem from './ReversalItem.svelte';
  import {ReversalLoader} from './reversal-loader.svelte';

  let {
    api,
    writingSystem,
    language,
    label,
    search,
    matchDiacritics = $bindable(),
    selectedEntryId,
    href,
    onSelect,
  }: {
    api: IMiniLcmJsInvokable;
    writingSystem: string | undefined;
    /** The name of the index's language, if the project has more than one index */
    language?: string;
    label: string;
    search: string;
    matchDiacritics: boolean;
    selectedEntryId: string;
    href: (entryId: string) => string;
    onSelect: (entryId: string) => void;
  } = $props();

  const viewService = useViewService();
  const projectEventBus = useProjectEventBus();
  const BUFFER_PX = 450;

  let vList = $state<VListHandle>();
  let listElem = $state<HTMLElement>();

  function renderedRows(): [first: number, last: number] {
    if (!vList) return [0, 0];
    const top = vList.getScrollOffset();
    return [vList.findItemIndex(Math.max(0, top - BUFFER_PX)), vList.findItemIndex(top + vList.getViewportSize() + BUFFER_PX)];
  }

  const loader = $derived.by(() => {
    const currentApi = api;
    return untrack(() => new ReversalLoader(currentApi, () => ({writingSystem, search: search.trim(), matchDiacritics}), renderedRows));
  });
  watch(() => loader, (_, previous) => previous?.destroy());
  onDestroy(() => loader.destroy());

  // Headwords and glosses are part of the rows. A sync can also change only the reversal entries, which no other event tells.
  projectEventBus.onEntriesChanged(() => loader.refreshSoon());
  projectEventBus.onSync(event => {
    if (event.status === SyncStatus.Success) loader.refreshSoon();
  });

  // The rows of another language would be wrong while its own load, so they give way to the skeletons
  const results = $derived(loader.results?.query.writingSystem === writingSystem ? loader.results : undefined);
  const SKELETON_ROWS = 6;
  const indexes = $derived(Array.from({length: results?.ids.length ?? SKELETON_ROWS}, (_, i) => i));

  const expanded = new SvelteSet<string>();
  // derived, because a refresh replaces the results but not the query, and must leave the list where it is
  const shownQuery = $derived(JSON.stringify(results?.query));
  watch(() => shownQuery, (query, previous) => {
    expanded.clear();
    // the first rows are at the top anyway, and virtua scrolls so late that it would undo what the user does by then
    if (query && previous) vList?.scrollTo(0);
  });

  const replacing = $derived(loader.loading && !loader.error && !!results);
  const progressBar = useDelayedIndicator(() => replacing, {showDelay: 400, minVisible: 200});

  let retrying = $state(false);
  async function retry() {
    retrying = true;
    await loader.retry();
    retrying = false;
  }

  // A row loads only after staying mounted a moment, so flinging past rows fetches nothing
  function loadIfRowStays(index: number): Attachment {
    return () => {
      if (!results) return;
      const timer = setTimeout(() => void loader.loadRow(index), 150);
      return () => clearTimeout(timer);
    };
  }

  // Keeps the row with the focus, which scrolling away would otherwise remove
  let focusedRow = $state<number>();
  function onfocusin(event: FocusEvent) {
    const index = (event.target as Element).closest('[data-index]')?.getAttribute('data-index');
    focusedRow = index ? Number(index) : undefined;
  }

  // On a phone the open word takes the place of the list, which loses its scroll position while hidden
  let opened: {entryId: string, rowId: string} | undefined;
  let offset = 0;
  function select(entryId: string, rowId: string) {
    opened = {entryId, rowId};
    onSelect(entryId);
  }
  function keepPlaceWhileHidden(element: HTMLElement) {
    let hidden = !element.clientHeight;
    const observer = new ResizeObserver(() => {
      if (hidden === !element.clientHeight) return;
      hidden = !hidden;
      if (!hidden) void restorePlace(element, offset);
    });
    observer.observe(element);
    return () => observer.disconnect();
  }
  async function restorePlace(element: HTMLElement, to: number) {
    // virtua measures its viewport again first
    await new Promise(requestAnimationFrame);
    vList?.scrollTo(to);
    await new Promise(requestAnimationFrame);
    await tick();
    if (!opened || (document.activeElement && document.activeElement !== document.body)) return;
    element.querySelector<HTMLElement>(`[data-reversal-id="${opened.rowId}"] a[data-entry-id="${opened.entryId}"]`)?.focus({preventScroll: true});
  }
  function onscroll(newOffset: number) {
    if (listElem?.clientHeight) offset = newOffset;
  }

  const status = $derived.by(() => {
    if (!results || loader.loading || !results.query.search) return '';
    return $plural(results.ids.length, {one: '# result', other: '# results'});
  });
  const noneFound = $derived(language
    ? pt($t`No reversal entries found in ${language}`, $t`No meanings found in ${language}`, viewService.currentView)
    : pt($t`No reversal entries found`, $t`No meanings found`, viewService.currentView));
</script>

<p class="sr-only" role="status">{status}</p>
<div class="relative flex flex-col flex-1 min-h-0" bind:this={listElem} {onfocusin} {@attach keepPlaceWhileHidden}>
  {#if progressBar.visible}
    <div class="absolute inset-x-0 top-0 z-10 h-0.5 overflow-hidden bg-primary/20" role="progressbar" aria-label={$t`Loading...`}>
      <div class="h-full w-2/5 bg-primary animate-indeterminate-bar motion-reduce:animate-none"></div>
    </div>
  {/if}
  {#if loader.error && !results}
    <div class="flex flex-col items-center justify-center h-full gap-4 px-4" role="alert">
      <p class="flex items-center gap-2 text-muted-foreground">
        <Icon icon="i-mdi-alert-circle-outline" />
        {pt($t`Failed to load reversal entries`, $t`Failed to load the meaning index`, viewService.currentView)}
      </p>
      <Button variant="outline" icon="i-mdi-refresh" loading={retrying} onclick={retry}>{$t`Try again`}</Button>
    </div>
  {:else}
    {#if loader.error}
      <div class="flex flex-wrap items-center gap-2 mb-2 rounded-md border bg-muted/50 px-3 py-2 text-sm text-muted-foreground" role="alert">
        <Icon icon="i-mdi-alert-circle-outline" class="shrink-0" />
        <p class="flex-1 min-w-40">
          {#if loader.loading}
            {$t`Couldn't load results for this search. Showing the previous results.`}
          {:else}
            {pt($t`Failed to load reversal entries`, $t`Failed to load the meaning index`, viewService.currentView)}
          {/if}
        </p>
        <Button class="ms-auto" variant="outline" size="sm" icon="i-mdi-refresh" loading={retrying} onclick={retry}>{$t`Try again`}</Button>
      </div>
    {/if}
    {#if results?.ids.length === 0}
      <div class="flex flex-col items-center justify-center h-full gap-1 px-4 text-center text-muted-foreground" role="status">
        <p>{noneFound}</p>
        {#if results.query.matchDiacritics && results.query.search}
          <p class="text-sm">
            {$t`Diacritics must match exactly.`}
            <button type="button" class="underline hover:text-foreground" onclick={() => matchDiacritics = false}>{$t`Ignore diacritics`}</button>
          </p>
        {/if}
      </div>
    {:else}
      <div class={cn('flex-1 min-h-0 transition-opacity', progressBar.visible && replacing && 'opacity-60')}>
        <VList
          bind:this={vList}
          data={indexes}
          getKey={index => results?.ids[index] ?? `skeleton-${index}`}
          role="list"
          aria-label={label}
          aria-busy={loader.loading && !loader.error}
          class="h-full p-0.5 md:pr-3 after:h-8 after:block"
          bufferSize={BUFFER_PX}
          keepMounted={focusedRow !== undefined && focusedRow < indexes.length ? [focusedRow] : undefined}
          itemProps={({index}) => results
            ? {'role': 'listitem', 'aria-setsize': results.ids.length, 'aria-posinset': index + 1, 'data-index': index}
            : {'aria-hidden': true}}
          {onscroll}
        >
          {#snippet children(index: number)}
            {@const row = results?.rows.get(results.ids[index])}
            {#if row && results}
              <div class="mb-2 rounded bg-muted px-4 py-3 shadow-sm" {@attach highlightSearchMatches(results.query.search, {matchDiacritics: results.query.matchDiacritics})}>
                <ReversalItem {row} writingSystem={results.query.writingSystem ?? ''} search={results.query.search} matchDiacritics={results.query.matchDiacritics}
                  {expanded} {selectedEntryId} {href} onSelect={select} />
              </div>
            {:else if row === undefined}
              <div class="mb-2 rounded bg-muted px-4 py-3" aria-hidden="true" data-skeleton {@attach loadIfRowStays(index)}>
                <div class="h-5 my-1 w-1/3 rounded bg-muted-foreground/20 motion-safe:animate-pulse"></div>
                <div class="h-4 my-2 w-2/3 rounded bg-muted-foreground/20 motion-safe:animate-pulse"></div>
              </div>
            {/if}
          {/snippet}
        </VList>
      </div>
    {/if}
  {/if}
</div>
