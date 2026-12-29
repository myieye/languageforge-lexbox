<script lang="ts">
  import {Button} from '$lib/components/ui/button';
  import {formatNumber} from '$lib/components/ui/format';
  import {Icon} from '$lib/components/ui/icon';
  import {Progress} from '$lib/components/ui/progress';
  import {SidebarTrigger} from '$lib/components/ui/sidebar';
  import {Skeleton} from '$lib/components/ui/skeleton';
  import * as Tabs from '$lib/components/ui/tabs';
  import EditEntryDialog from '$lib/entry-editor/EditEntryDialog.svelte';
  import {useSaveHandler} from '$lib/services/save-event-service.svelte';
  import {useMiniLcmApi} from '$lib/services/service-provider';
  import {FROM_DUPLICATES, mergeParams} from '$lib/utils/search-params';
  import {useViewService} from '$lib/views/view-service.svelte';
  import {pt} from '$lib/views/view-text';
  import {useWritingSystemService} from '$project/data';
  import {useMorphTypesService} from '$project/data/morph-types.svelte';
  import {resource, watch} from 'runed';
  import {onDestroy, tick} from 'svelte';
  import {SvelteMap} from 'svelte/reactivity';
  import {navigate, useRouter} from 'svelte-routing';
  import {plural, t} from 'svelte-i18n-lingui';
  import type {DuplicateSet} from './duplicate-sets';
  import DuplicateSetCard from './DuplicateSetCard.svelte';
  import type {DuplicateStatus} from './duplicate-decisions';
  import {useDuplicatesService} from './duplicates-service.svelte';
  import type {WordMatchKind} from './word-match';

  const BATCH = 20;
  const api = useMiniLcmApi();
  const saveHandler = useSaveHandler();
  const viewService = useViewService();
  const writingSystemService = useWritingSystemService();
  const morphTypes = useMorphTypesService();
  const duplicates = useDuplicatesService();
  const {base} = useRouter();
  const view = $derived(viewService.currentView);

  let ready = $state(false);
  let failed = $state(false);
  let limit = $state(BATCH);
  let announcement = $state('');
  let openWordId = $state<string>();
  let wordOpen = $state(false);
  let root = $state<HTMLElement>();
  /** Decided since the page opened. They keep their place, with Undo, so that nothing jumps. */
  const decided = new SvelteMap<string, {status: DuplicateStatus; name: string}>();

  // Headwords depend on both, so comparing without them would give other sets
  const canCompare = $derived(writingSystemService.loaded && (morphTypes.current.length > 0 || !!morphTypes.error));
  const headwordsDependOn = $derived(JSON.stringify([
    writingSystemService.vernacularNoAudio.map(ws => ws.wsId), writingSystemService.analysisNoAudio.map(ws => ws.wsId), morphTypes.prefixes, morphTypes.suffixes,
  ]));
  watch([() => canCompare, () => headwordsDependOn], ([can], [couldBefore]) => {
    if (!can) return;
    if (couldBefore) void duplicates.compareAgain();
    else void open();
  });
  onDestroy(() => duplicates.close());

  async function open() {
    failed = false;
    try {
      await saveHandler.settled();
      await duplicates.open();
      ready = true;
      await returnToLastOpened();
    } catch (error) {
      failed = true;
      throw error;
    }
  }

  const listed = $derived(duplicates.sets?.filter(set => decided.has(set.key) || duplicates.statusOf(set) === duplicates.showing) ?? []);
  const shown = $derived(listed.slice(0, limit));
  const loading = $derived(!failed && (!ready || !duplicates.sets || !duplicates.decisionsLoaded));

  const words = resource([() => shown.flatMap(set => set.ids).join(' '), () => duplicates.revision], async ([ids]) => {
    const entries = ids ? await api.getEntriesByIds([...new Set(ids.split(' '))]) : [];
    return new Map(entries.map(entry => [entry.id, entry]));
  });
  function wordsOf(set: DuplicateSet) {
    const loaded = words.current;
    const entries = loaded && set.ids.flatMap(id => loaded.get(id) ?? []);
    // With fewer than two, the rest is either loading or gone
    return entries && entries.length === set.ids.length ? entries : !words.loading && entries && entries.length > 1 ? entries : undefined;
  }

  const labels: Record<WordMatchKind, {likely: string; other: string; note?: string}> = $derived({
    'same-word': {
      likely: pt($t`Same headword and the same gloss`, $t`Spelled the same, with the same meaning`, view),
      other: pt($t`Same headword`, $t`Spelled the same`, view),
      note: pt($t`Entries with the same headword are often different words.`, $t`Words that are spelled the same are often different words.`, view),
    },
    'spelling': {
      likely: pt($t`Only capital letters or accents differ, with the same gloss`, $t`Only capital letters or accents differ, with the same meaning`, view),
      other: $t`Only capital letters or accents differ`,
      note: $t`In some languages, an accent or tone mark makes a different word.`,
    },
    'similar': {likely: pt($t`Similar headword and the same gloss`, $t`Similar word with the same meaning`, view), other: ''},
  });

  function sectionOf({isAffix, kind, likely}: DuplicateSet): {heading: string; note?: string} {
    if (isAffix) return {heading: pt($t`Affixes`, $t`Prefixes and suffixes`, view), note: $t`They often look alike without being duplicates.`};
    return likely ? {heading: labels[kind].likely} : {heading: labels[kind].other, note: labels[kind].note};
  }

  watch(() => duplicates.showing, () => {
    decided.clear();
    limit = BATCH;
  }, {lazy: true});

  function merge(set: DuplicateSet, ids: [string, string]) {
    const waiting = listed.filter(({key}) => !decided.has(key));
    duplicates.lastOpened = {set, index: waiting.findIndex(({key}) => key === set.key)};
    navigate(`${$base.uri}/merge?${mergeParams(...ids)}`, {state: FROM_DUPLICATES});
  }

  /** To the same set after Cancel, or to the one that took its place after a merge */
  async function returnToLastOpened() {
    const last = duplicates.lastOpened;
    duplicates.lastOpened = undefined;
    if (!last) return;
    const same = listed.findIndex(({key}) => key === last.set.key);
    const index = same >= 0 ? same : Math.min(last.index, listed.length - 1);
    limit = Math.max(limit, Math.ceil((index + 1) / BATCH) * BATCH);
    await tick();
    const heading = () => root?.querySelectorAll('[data-set]')[index]?.querySelector<HTMLElement>('[data-set-heading]');
    // Its words are still being loaded
    for (let i = 0; i < 100 && index >= 0 && !heading(); i++) await new Promise(resolve => setTimeout(resolve, 20));
    heading()?.scrollIntoView({block: 'center'});
    heading()?.focus({preventScroll: true});
  }

  async function decide(set: DuplicateSet, status: DuplicateStatus, name: string) {
    decided.set(set.key, {status, name});
    announcement = statusText(status);
    await tick();
    find(set, '[data-action=undo]')?.focus();
    await saveDecision(set, status);
  }
  async function undo(set: DuplicateSet) {
    const status = decided.get(set.key)?.status;
    decided.delete(set.key);
    announcement = $t`Undone`;
    // Its words may be new to the page
    await saveDecision(set, duplicates.showing);
    await tick();
    find(set, `[data-action=${status}]`)?.focus();
  }
  async function saveDecision(set: DuplicateSet, status: DuplicateStatus) {
    try {
      await duplicates.decide(set, status);
    } catch (error) {
      // It is not kept, so don't say that it is
      decided.delete(set.key);
      throw error;
    }
  }
  function find(set: DuplicateSet, selector: string) {
    return root?.querySelector<HTMLElement>(`[data-set="${CSS.escape(set.key)}"] ${selector}`);
  }

  function statusText(status: DuplicateStatus): string {
    if (status === 'different') return $t`Marked as not duplicates`;
    if (status === 'later') return $t`Moved to "Later"`;
    return $t`Back in "To check"`;
  }
</script>

{#snippet tab(status: DuplicateStatus, label: string)}
  <Tabs.Trigger value={status} class="h-auto min-h-11 grow whitespace-normal">
    {label}
    {#if !loading && !failed}<span class="ms-1 text-muted-foreground tabular-nums">{formatNumber(duplicates.counts[status])}</span>{/if}
  </Tabs.Trigger>
{/snippet}

<div class="flex h-full flex-col">
  <header class="flex items-center gap-2 border-b p-2 md:p-4">
    <SidebarTrigger icon="i-mdi-menu" class="aspect-square shrink-0 p-0" />
    <h1 class="min-w-0 grow text-xl font-semibold">{$t`Possible duplicates`}</h1>
  </header>

  <div class="min-h-0 grow overflow-y-auto p-3 md:p-4" bind:this={root}>
    <div class="mx-auto max-w-3xl space-y-4">
      <p>{pt(
        $t`These entries look alike, but they can still be different words. Merge two only if they are the same word.`,
        $t`These words look alike, but they can still be different words. Merge two only if they are the same word.`, view)}</p>

      <Tabs.Root bind:value={() => duplicates.showing, value => duplicates.showing = value}>
        <Tabs.List class="h-auto w-full flex-wrap">
          {@render tab('check', $t`To check`)}
          {@render tab('later', $t`Later`)}
          {@render tab('different', $t`Not duplicates`)}
        </Tabs.List>
      </Tabs.Root>
      <p class="text-sm text-muted-foreground">{$t`"Later" and "Not duplicates" are saved only on this device. Other people don't see them.`}</p>

      {#if failed}
        <div class="flex flex-col items-center gap-3 p-6 text-center">
          <p>{$t`The list couldn't be loaded.`}</p>
          <Button variant="outline" onclick={() => void open()}>{$t`Try again`}</Button>
        </div>
      {:else if loading}
        <div class="space-y-3" aria-busy="true" data-testid="duplicates-loading">
          {#if duplicates.progress}
            {@const {done, total} = duplicates.progress}
            <p id="duplicates-progress">{pt($t`Comparing all entries...`, $t`Comparing all words...`, view)}</p>
            <Progress value={done} max={Math.max(total, 1)} aria-labelledby="duplicates-progress" />
          {/if}
          <Skeleton class="h-40 w-full" /><Skeleton class="h-40 w-full" />
        </div>
      {:else}
        {#each shown as set, i (set.key)}
          {@const done = decided.get(set.key)}
          {@const {heading, note} = sectionOf(set)}
          {#if !i || heading !== sectionOf(shown[i - 1]).heading}
            <div class="pt-2">
              <h2 class="font-medium">{heading}</h2>
              {#if note}
                <p class="text-sm text-muted-foreground">{note}</p>
              {/if}
            </div>
          {/if}
          <div data-set={set.key}>
            {#if done}
              <div class="flex items-center gap-2 rounded-lg border bg-muted/50 px-3 py-1 md:px-4" data-testid="duplicate-decided">
                <Icon icon="i-mdi-check" class="shrink-0 text-muted-foreground" />
                <p class="min-w-0 grow wrap-anywhere"><span class="font-semibold">{done.name}</span> · {statusText(done.status)}</p>
                <Button variant="link" class="min-h-11 shrink-0" onclick={() => undo(set)} data-action="undo">{$t`Undo`}</Button>
              </div>
            {:else}
              <DuplicateSetCard
                {set}
                entries={wordsOf(set)}
                status={duplicates.showing}
                onmerge={ids => merge(set, ids)}
                ondecide={(status, name) => decide(set, status, name)}
                onopen={(id) => { openWordId = id; wordOpen = true; }}
              />
            {/if}
          </div>
        {:else}
          <div class="flex flex-col items-center gap-3 p-6 text-center" data-testid="duplicates-empty">
            {#if duplicates.showing !== 'check'}
              <p>{$t`Nothing here`}</p>
              <Button variant="outline" onclick={() => duplicates.showing = 'check'}>{$t`Go to "To check"`}</Button>
            {:else}
              <Icon icon="i-mdi-check-circle-outline" class="size-16 text-primary" />
              <p>{duplicates.sets?.length ? $t`Nothing left to check` : $t`No possible duplicates found`}</p>
            {/if}
          </div>
        {/each}
        {#if listed.length > shown.length}
          {@const left = listed.length - shown.length}
          <Button variant="outline" class="min-h-11 w-full" onclick={() => limit += BATCH}>{$plural(left, {one: 'Show more (# left)', other: 'Show more (# left)'})}</Button>
        {/if}
      {/if}
    </div>
  </div>
  <p class="sr-only" aria-live="polite">{announcement}</p>
</div>

<EditEntryDialog bind:open={wordOpen} entryId={openWordId} />
