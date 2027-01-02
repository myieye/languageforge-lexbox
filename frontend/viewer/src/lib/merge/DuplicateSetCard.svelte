<script lang="ts">
  import {unwrittenName} from '$lib/components/dictionary/unwritten-word';
  import DictionaryEntry from '$lib/components/dictionary/DictionaryEntry.svelte';
  import ListItem from '$lib/components/ListItem.svelte';
  import {Button} from '$lib/components/ui/button';
  import {Checkbox} from '$lib/components/ui/checkbox';
  import {Icon} from '$lib/components/ui/icon';
  import {Skeleton} from '$lib/components/ui/skeleton';
  import type {IEntry} from '$lib/dotnet-types';
  import {useViewService} from '$lib/views/view-service.svelte';
  import {pt} from '$lib/views/view-text';
  import {useWritingSystemService} from '$project/data';
  import {SvelteSet} from 'svelte/reactivity';
  import {t} from 'svelte-i18n-lingui';
  import type {DuplicateSet} from './duplicate-sets';
  import type {DuplicateStatus} from './duplicate-decisions';
  import {useMergeLabels} from './merge-labels';
  import {comparable, differentForms, sharedGlosses, whatDiffers} from './word-match';

  const {set, entries, status, onmerge, ondecide, onopen}: {
    set: DuplicateSet;
    /** Undefined while they load. A word that is gone meanwhile is missing. */
    entries: IEntry[] | undefined;
    status: DuplicateStatus;
    onmerge: (ids: [string, string]) => void;
    ondecide: (status: DuplicateStatus, name: string) => void;
    onopen: (id: string) => void;
  } = $props();

  const MAX_WORDS = 6;
  const viewService = useViewService();
  const writingSystemService = useWritingSystemService();
  const labels = useMergeLabels();
  const view = $derived(viewService.currentView);
  const uid = $props.id();

  let showAll = $state(false);
  const chosen = new SvelteSet<string>();
  let mustChoose = $state(false);
  let list = $state<HTMLElement>();

  const words = $derived(entries && [...entries].sort((a, b) => labels.word(a).localeCompare(labels.word(b)) || a.homographNumber - b.homographNumber));
  const shown = $derived(showAll ? words : words?.slice(0, MAX_WORDS));
  const name = $derived([...new Set(words?.map(word => writingSystemService.viewBestHeadword(word, view) || unwrittenName(word, writingSystemService.vernacular)))].slice(0, MAX_WORDS).join(' / '));
  const isPair = $derived(set.ids.length === 2);
  // Only what is still there: a word can be merged away while its box is checked
  const chosenIds = $derived(words?.map(({id}) => id).filter(id => chosen.has(id)) ?? []);

  /** What speaks for and against one word, as far as the texts tell */
  const hints = $derived.by(() => {
    if (!words || words.length < 2) return [];
    const compared = words.slice(0, 20).map(word => comparable(word, writingSystemService));
    const pairs = compared.flatMap((a, i) => compared.slice(i + 1).map(b => [a, b] as const));
    const result: string[] = [];
    const differences = pairs.flatMap(([a, b]) => differentForms(a, b));
    if (set.kind === 'spelling') {
      const folded = differences.filter(([a, b]) => a.folded === b.folded).map(([a, b]) => whatDiffers(a.exact, b.exact));
      const [letterCase, accents] = [folded.some(d => d.letterCase), folded.some(d => d.accents)];
      result.push(letterCase && accents ? $t`Capital letters and accents differ` : accents ? $t`Accents differ` : $t`Capital letters differ`);
    }
    const others = set.kind === 'similar' ? [] : differences.filter(([a, b]) => set.kind === 'same-word' || a.folded !== b.folded);
    const different = [...new Set(others.map(([{wsId}]) => labels.writingSystem(wsId)))].join(', ');
    if (different) result.push($t`Different in ${different}`);
    const alike = pairs.filter(([a, b]) => sharedGlosses(a, b).length).length;
    if (!alike && pairs.some(([a, b]) => sharedGlosses(a, b, true).length)) result.push(pt($t`Same gloss, but different grammatical info`, $t`Same meaning, but another part of speech`, view));
    else if (!alike) result.push(pt($t`No gloss in common`, $t`No meaning in common`, view));
    else if (alike === pairs.length) result.push(pt($t`Same gloss`, $t`Same meaning`, view));
    else result.push(pt($t`Only some have the same gloss`, $t`Only some have the same meaning`, view));
    if (words.some(word => linkedIds(word).some(id => !!id && set.ids.includes(id)))) result.push($t`Linked to each other`);
    return result;
  });

  function linkedIds(word: IEntry): (string | undefined)[] {
    return [
      ...word.components.map(link => link.componentEntryId), ...word.complexForms.map(link => link.complexFormEntryId),
      ...word.variantOf.map(link => link.mainEntryId), ...word.variants.map(link => link.variantEntryId),
    ];
  }

  function merge() {
    const ids = isPair ? words?.map(({id}) => id) : chosenIds;
    if (ids?.length === 2) return onmerge([ids[0], ids[1]]);
    mustChoose = true;
    list?.querySelector<HTMLElement>('[role=checkbox]')?.focus();
  }
  function choose(id: string, checked: boolean) {
    if (checked) chosen.add(id);
    else chosen.delete(id);
    if (chosenIds.length === 2) mustChoose = false;
  }
</script>

<section class="rounded-lg border p-3 md:p-4" aria-labelledby="{uid}-name" data-testid="duplicate-set" data-kind={set.kind}>
  {#if words && shown}
    <h3 id="{uid}-name" tabindex="-1" class="font-semibold wrap-anywhere outline-none" data-set-heading>{name}</h3>
    <p class="mb-2 text-sm text-muted-foreground" data-testid="duplicate-hints">{hints.join(' · ')}</p>
    <div class="space-y-2" bind:this={list}>
      {#if !isPair && status !== 'different'}
        <p id="{uid}-choose" class={mustChoose ? 'text-sm font-medium text-destructive' : 'text-sm'} role={mustChoose ? 'alert' : undefined}>
          {pt($t`Select the two entries that are the same.`, $t`Select the two that are the same word.`, view)}
        </p>
      {/if}
      {#each shown as word (word.id)}
        <div class="flex items-center gap-1">
          {#if !isPair && status !== 'different'}
            <!-- The label makes the target large enough for a finger -->
            <label class="flex size-11 shrink-0 cursor-pointer items-center justify-center">
              <Checkbox
                class="size-5"
                aria-label={labels.word(word)}
                aria-describedby="{uid}-choose"
                aria-invalid={mustChoose || undefined}
                bind:checked={() => chosen.has(word.id), checked => choose(word.id, checked)}
              />
            </label>
          {/if}
          <ListItem class="min-w-0" onclick={() => onopen(word.id)} role={undefined} data-testid="duplicate-word">
            <DictionaryEntry entry={word} inline hideExamples respectView={false} class="wrap-anywhere" />
            <span class="mt-1 text-sm text-muted-foreground">{labels.sizes(word)}</span>
          </ListItem>
        </div>
      {/each}
      {#if words.length > shown.length}
        <Button variant="ghost" class="min-h-11" onclick={() => showAll = true}>{$t`Show all ${words.length}`}</Button>
      {/if}
    </div>
    <div class="mt-3 flex flex-wrap gap-2">
      {#if status !== 'different'}
        <Button class="min-h-11" icon="i-mdi-call-merge" onclick={merge} data-action="merge" aria-describedby="{uid}-name">{$t`Merge`}</Button>
        <Button class="min-h-11" variant="outline" onclick={() => ondecide('different', name)} data-action="different" aria-describedby="{uid}-name">
          {isPair ? $t`Not duplicates` : pt($t`All are different entries`, $t`All are different words`, view)}
        </Button>
      {/if}
      {#if status === 'check'}
        <Button class="min-h-11" variant="ghost" onclick={() => ondecide('later', name)} data-action="later" aria-describedby="{uid}-name">{$t`Later`}</Button>
      {:else}
        <Button class="min-h-11" variant="outline" onclick={() => ondecide('check', name)} data-action="check" aria-describedby="{uid}-name"><Icon icon="i-mdi-undo" />{$t`Check again`}</Button>
      {/if}
    </div>
  {:else}
    <div class="space-y-3" aria-busy="true"><Skeleton class="h-5 w-1/3" /><Skeleton class="h-14 w-full" /><Skeleton class="h-14 w-full" /></div>
  {/if}
</section>
