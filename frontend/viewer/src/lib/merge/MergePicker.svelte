<script lang="ts">
  import Loading from '$lib/components/Loading.svelte';
  import ListItem from '$lib/components/ListItem.svelte';
  import DictionaryEntry from '$lib/components/dictionary/DictionaryEntry.svelte';
  import {Badge} from '$lib/components/ui/badge';
  import * as Dialog from '$lib/components/ui/dialog';
  import {Icon} from '$lib/components/ui/icon';
  import {ComposableInput} from '$lib/components/ui/input';
  import {SortField, type IEntry} from '$lib/dotnet-types';
  import {usePlatformFeaturesService} from '$lib/services/platform-features-service';
  import {useMiniLcmApi} from '$lib/services/service-provider';
  import {DEFAULT_DEBOUNCE_TIME} from '$lib/utils/time';
  import {useViewService} from '$lib/views/view-service.svelte';
  import {pt} from '$lib/views/view-text';
  import {useWritingSystemService} from '$project/data';
  import {resource} from 'runed';
  import {plural, t} from 'svelte-i18n-lingui';
  import {getMergeQueries, rankMergeCandidates, type MergeCandidateKind} from './merge-candidates';
  import {useMergeLabels} from './merge-labels';
  import {planMerge} from './merge-plan';

  let {open = $bindable(false), entry, onpick}: {
    open?: boolean;
    entry: IEntry;
    onpick: (other: IEntry) => void;
  } = $props();

  const FETCH_COUNT = 30;
  const api = useMiniLcmApi();
  const platform = usePlatformFeaturesService();
  const viewService = useViewService();
  const writingSystemService = useWritingSystemService();
  const labels = useMergeLabels();
  const view = $derived(viewService.currentView);
  let search = $state('');

  const find = (text: string, writingSystem = 'default') => api.searchEntries(text, {
    offset: 0, count: FETCH_COUNT, order: {field: SortField.SearchRelevance, writingSystem, ascending: true},
  });

  const suggestions = resource(() => open ? entry : undefined, async (entry) => {
    if (!entry) return [];
    const queries = getMergeQueries(entry, writingSystemService);
    const results = await Promise.all([
      ...queries.vernacular.map(query => find(query.exact, query.wsId)),
      ...queries.analysis.map(query => find(query.exact)),
    ]);
    return rankMergeCandidates(entry, results, queries, writingSystemService);
  }, {initialValue: []});
  const found = resource(() => search.trim(), text => text ? find(text) : Promise.resolve([]), {initialValue: [], debounce: DEFAULT_DEBOUNCE_TIME});

  const groupLabels: Record<MergeCandidateKind, string> = $derived({
    'same-word': pt($t`Same headword`, $t`Same word`, view),
    'spelling': $t`Differs only in case or accents`,
    'similar-word': pt($t`Similar headword`, $t`Similar word`, view),
    'same-meaning': pt($t`Similar gloss`, $t`Similar meaning`, view),
  });
  const groups = $derived.by(() => {
    if (search.trim()) return [{label: '', entries: found.current.filter(({id}) => id !== entry.id)}];
    return (['same-word', 'spelling', 'similar-word', 'same-meaning'] as const)
      .map(kind => ({label: groupLabels[kind], entries: suggestions.current.filter(candidate => candidate.kind === kind).map(candidate => candidate.entry).slice(0, 8)
        // Those that can't be merged stay visible, so that nobody searches for them, but last
        .sort((a, b) => Number(!!refusal(a)) - Number(!!refusal(b)))}))
      .filter(({entries}) => entries.length);
  });
  const loading = $derived(search.trim() ? found.loading : suggestions.loading);

  function refusal(other: IEntry): string | undefined {
    const {problem} = planMerge(entry, other);
    if (problem === 'morphType') return $t`Can't merge a stem and an affix`;
    if (problem === 'loop') return $t`Would make a circle of links`;
    return undefined;
  }

  function sizes(other: IEntry): string {
    const examples = other.senses.reduce((sum, sense) => sum + sense.exampleSentences.length, 0);
    const pictures = other.senses.reduce((sum, sense) => sum + (sense.pictures?.length ?? 0), 0);
    const links = other.components.length + other.complexForms.length + other.variantOf.length + other.variants.length;
    return [
      pt($plural(other.senses.length, {one: '# sense', other: '# senses'}), $plural(other.senses.length, {one: '# meaning', other: '# meanings'}), view),
      examples && $plural(examples, {one: '# example', other: '# examples'}),
      pictures && $plural(pictures, {one: '# picture', other: '# pictures'}),
      links && $plural(links, {one: '# linked word', other: '# linked words'}),
    ].filter(Boolean).join(' · ');
  }

  $effect(() => {
    if (!open) search = '';
  });
</script>

<Dialog.Root bind:open>
  <Dialog.Content class="sm:min-h-[min(calc(100%-16px),30rem)]" style="grid-template-rows: auto 1fr">
    <Dialog.Header>
      <Dialog.Title class="mb-4 pe-8 text-start wrap-anywhere">{$t`Merge ${labels.word(entry)} with...`}</Dialog.Title>
      <ComposableInput bind:value={search} placeholder={pt($t`Find entry...`, $t`Find word...`, view)} autofocus={platform.features.hasHardwareKeyboard} class="px-1">
        {#snippet before()}<Icon icon="i-mdi-book-search-outline" />{/snippet}
        {#snippet after()}{#if loading}<Loading />{/if}{/snippet}
      </ComposableInput>
    </Dialog.Header>
    <div class="space-y-4" aria-busy={loading} data-testid="merge-candidates">
      {#each groups as {label, entries} (label)}
        <section aria-label={label || $t`Results`}>
          {#if label}<h3 class="mb-1.5 text-sm font-medium text-muted-foreground">{label}</h3>{/if}
          <div class="space-y-2">
            {#each entries as other (other.id)}
              {@const reason = refusal(other)}
              <ListItem disabled={!!reason} data-testid="merge-candidate" onclick={() => { open = false; onpick(other); }}>
                <DictionaryEntry entry={other} inline hideExamples respectView={false} class="wrap-anywhere" />
                <span class="mt-1 flex flex-wrap items-center gap-2 text-sm text-muted-foreground">
                  {sizes(other)}
                  {#if reason}<Badge variant="outline" class="border-destructive text-destructive">{reason}</Badge>{/if}
                </span>
              </ListItem>
            {/each}
          </div>
        </section>
      {/each}
      {#if !loading && !groups.some(({entries}) => entries.length)}
        <p class="p-4 text-center text-muted-foreground">
          {#if search.trim()}
            {pt($t`No entries found`, $t`No words found`, view)}
          {:else}
            {pt($t`No similar entries found. Search for the one to merge with.`, $t`No similar words found. Search for the one to merge with.`, view)}
          {/if}
        </p>
      {/if}
    </div>
  </Dialog.Content>
</Dialog.Root>
