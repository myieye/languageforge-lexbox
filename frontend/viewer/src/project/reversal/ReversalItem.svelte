<script lang="ts">
  import {unwrittenName} from '$lib/components/dictionary/unwritten-word';
  import {tick} from 'svelte';
  import type {SvelteSet} from 'svelte/reactivity';
  import type {IReversalIndexRow} from '$lib/dotnet-types/generated-types/MiniLcm/Models/IReversalIndexRow';
  import type {IReversalWord} from '$lib/dotnet-types/generated-types/MiniLcm/Models/IReversalWord';
  import {Button} from '$lib/components/ui/button';
  import HomographNumber from '$lib/components/dictionary/HomographNumber.svelte';
  import {useWritingSystemService} from '$project/data';
  import {useViewService} from '$lib/views/view-service.svelte';
  import {pt} from '$lib/views/view-text';
  import {cn} from '$lib/utils';
  import {plural, t} from 'svelte-i18n-lingui';
  import ReversalItem from './ReversalItem.svelte';
  import {firstWords, groupWords, subentriesToShow} from './reversal-row';

  let {
    row,
    writingSystem,
    search,
    matchDiacritics,
    expanded,
    selectedEntryId,
    href,
    onSelect,
    depth = 0,
  }: {
    row: IReversalIndexRow;
    writingSystem: string;
    search: string;
    matchDiacritics: boolean;
    /** What the user opened with "Show more". Kept by the list, because a row is destroyed when it scrolls away. */
    expanded: SvelteSet<string>;
    selectedEntryId: string;
    href: (entryId: string) => string;
    onSelect: (entryId: string, rowId: string) => void;
    depth?: number;
  } = $props();

  const writingSystemService = useWritingSystemService();
  const viewService = useViewService();

  const words = $derived(firstWords(groupWords(row.words), expanded.has(`words-${row.id}`)));
  const subentries = $derived(expanded.has(`subentries-${row.id}`) ? row.subentries : subentriesToShow(row, search, {matchDiacritics}));
  const hiddenSubentryCount = $derived(row.subentries.length - subentries.length);
  const otherWs = $derived(row.textWritingSystem);

  let wordList = $state<HTMLElement>();
  let subentryList = $state<HTMLElement>();

  function gloss(word: IReversalWord): string {
    return writingSystemService.first(word.gloss, writingSystemService.analysisNoAudio.filter(ws => ws.wsId === writingSystem))
      || writingSystemService.viewFirstGlossOrDef(word, viewService.currentView);
  }

  // The button is gone afterwards, so the focus goes to what it uncovered
  async function showAllWords() {
    const next = words.shown.length;
    expanded.add(`words-${row.id}`);
    await tick();
    wordList?.children[next]?.querySelector('a')?.focus();
  }

  async function showAllSubentries() {
    expanded.add(`subentries-${row.id}`);
    await tick();
    subentryList?.focus();
  }

  function onclick(event: MouseEvent, entryId: string) {
    // leave opening in a new tab or window to the browser
    if (event.ctrlKey || event.metaKey || event.shiftKey || event.altKey) return;
    event.preventDefault();
    onSelect(entryId, row.id);
  }
</script>

<div data-reversal-id={row.id}>
  <p class={cn('wrap-break-word', depth ? 'text-base' : 'text-lg font-medium')}>
    {#if row.text}
      {#if otherWs}
        <span class="text-xs font-normal text-muted-foreground" data-no-search-highlight>{writingSystemService.getWritingSystem(otherWs)?.abbreviation || otherWs}</span>
      {/if}
      <bdi lang={otherWs ?? writingSystem}>{row.text}</bdi>
    {:else}
      <span class="italic text-muted-foreground" data-no-search-highlight>{pt($t`No form`, $t`No text`, viewService.currentView)}</span>
    {/if}
  </p>
  {#if words.shown.length}
    <ul bind:this={wordList} data-no-search-highlight>
      {#each words.shown as {entryId, senses} (entryId)}
        {@const headword = writingSystemService.viewBestHeadwordIn(senses[0], viewService.currentView)}
        {@const glosses = [...new Set(senses.map(gloss).filter(Boolean))]}
        <li>
          <!-- eslint-disable svelte/no-navigation-without-resolve -->
          <a
            href={href(entryId)}
            data-entry-id={entryId}
            aria-current={selectedEntryId === entryId ? 'true' : undefined}
            onclick={e => onclick(e, entryId)}
            class="flex flex-wrap items-center gap-x-3 -mx-2 px-2 py-1 min-h-11 md:min-h-8 rounded border-s-3 border-s-transparent outline-hidden hover:bg-primary/15 focus-visible:ring-[3px] focus-visible:ring-ring/50 aria-[current]:bg-primary/15 aria-[current]:border-s-primary"
          >
            <span class="min-w-0 wrap-break-word text-primary font-medium">
              {#if headword}<bdi lang={headword.ws.wsId}>{headword.value}</bdi><HomographNumber homographNumber={senses[0].homographNumber} />{:else}{unwrittenName({...senses[0], senses: []}, writingSystemService.vernacular)}{/if}
            </span>
            {#if glosses.length}
              <bdi class="min-w-0 wrap-break-word text-sm text-muted-foreground">{glosses.join('; ')}</bdi>
            {/if}
          </a>
          <!-- eslint-enable svelte/no-navigation-without-resolve -->
        </li>
      {/each}
    </ul>
    {#if words.hiddenCount}
      <Button variant="link" size="sm" class="px-0 max-md:min-h-11" onclick={showAllWords}>{$t`Show ${words.hiddenCount} more`}</Button>
    {/if}
  {:else if !row.subentries.length}
    <p class="text-sm text-muted-foreground" data-no-search-highlight>{pt($t`No linked senses`, $t`No linked words`, viewService.currentView)}</p>
  {/if}
  {#if subentries.length}
    <!-- Deep levels keep the indent of the third, so they still fit on a phone -->
    <ul bind:this={subentryList} tabindex="-1" class={cn('mt-1 space-y-1 outline-hidden', depth < 3 && 'ps-3 border-s')}>
      {#each subentries as subentry (subentry.id)}
        <li>
          <ReversalItem row={subentry} {writingSystem} {search} {matchDiacritics} {expanded} {selectedEntryId} {href} {onSelect} depth={depth + 1} />
        </li>
      {/each}
    </ul>
    {#if hiddenSubentryCount}
      <Button variant="link" size="sm" class="px-0 max-md:min-h-11" onclick={showAllSubentries}>
        {pt(
          $plural(hiddenSubentryCount, {one: 'Show # more subentry', other: 'Show # more subentries'}),
          $plural(hiddenSubentryCount, {one: 'Show # more below this', other: 'Show # more below this'}),
          viewService.currentView)}
      </Button>
    {/if}
  {/if}
</div>
