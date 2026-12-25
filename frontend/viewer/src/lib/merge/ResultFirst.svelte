<script lang="ts">
  import DictionaryEntry from '$lib/components/dictionary/DictionaryEntry.svelte';
  import {Badge} from '$lib/components/ui/badge';
  import {Button} from '$lib/components/ui/button';
  import * as Collapsible from '$lib/components/ui/collapsible';
  import * as DropdownMenu from '$lib/components/ui/dropdown-menu';
  import {Icon} from '$lib/components/ui/icon';
  import type {ISense} from '$lib/dotnet-types';
  import {useViewService} from '$lib/views/view-service.svelte';
  import {pt} from '$lib/views/view-text';
  import {useWritingSystemService} from '$project/data';
  import {tick} from 'svelte';
  import {plural, t} from 'svelte-i18n-lingui';
  import MeaningSummary from './MeaningSummary.svelte';
  import MergeChoice from './MergeChoice.svelte';
  import {useMergeLabels} from './merge-labels';
  import type {MergeState} from './merge-state.svelte';

  /** Design B: one page that shows the merged word as it will be. */
  const {merge, announce, onmakevariant}: {
    merge: MergeState;
    announce: (message: string) => void;
    onmakevariant?: () => void;
  } = $props();

  const viewService = useViewService();
  const writingSystemService = useWritingSystemService();
  const labels = useMergeLabels();
  const view = $derived(viewService.currentView);
  const plan = $derived(merge.plan);
  const targetName = $derived(labels.word(merge.target));
  const sourceName = $derived(labels.word(merge.source));
  const wordConflicts = $derived(plan.conflicts.filter(conflict => !conflict.senseId));
  const headwordsDiffer = $derived(wordConflicts.some(({field}) => field === 'lexemeForm' || field === 'citationForm'));
  const senses = $derived(plan.target.senses);
  const originals = $derived(new Map([...merge.target.senses, ...merge.source.senses].map(sense => [sense.id, sense])));

  const meaning = $derived(pt($t`Sense`, $t`Meaning`, view));
  function nameOf(sense: ISense): string {
    const number = senses.findIndex(({id}) => id === sense.id) + 1;
    const text = writingSystemService.viewFirstGlossOrDef(sense, view);
    return [`${meaning} ${number}`, text].filter(Boolean).join(': ');
  }
  function origin(id: string): string {
    return merge.source.senses.some(sense => sense.id === id) ? sourceName : targetName;
  }

  let list = $state<HTMLElement>();
  async function focusMeaning(id: string) {
    await tick();
    const top = merge.groupOf(id)[0];
    list?.querySelector<HTMLElement>(`[data-meaning="${top}"] h3`)?.focus();
  }
  function combine(a: ISense, b: ISense) {
    merge.combinePair(a.id, b.id);
    const top = senses.find(({id}) => id === merge.groupOf(a.id)[0]);
    if (top) announce($t`Combined into ${nameOf(top)}`);
    void focusMeaning(a.id);
  }
  function separate(id: string) {
    merge.separate(id);
    announce($t`Separated`);
    void focusMeaning(id);
  }
  function swap() {
    merge.swap();
    announce($t`${labels.word(merge.source)} will be merged into ${labels.word(merge.target)}`);
  }

  const alsoKept = $derived([
    plan.added.complexForms && $plural(plan.added.complexForms, {one: '# complex form', other: '# complex forms'}),
    plan.added.components && $plural(plan.added.components, {one: '# component', other: '# components'}),
    plan.added.variants && $plural(plan.added.variants, {one: '# variant', other: '# variants'}),
    plan.added.variantOf && $plural(plan.added.variantOf, {one: 'variant of # word', other: 'variant of # words'}),
    plan.added.publications && $plural(plan.added.publications, {one: '# publication', other: '# publications'}),
  ].filter(text => !!text));
</script>

<div class="mx-auto flex max-w-3xl flex-col gap-6">
  <section class="flex flex-wrap items-center gap-x-4 gap-y-2" aria-label={$t`Direction`}>
    <p class="min-w-0 grow basis-60 wrap-anywhere">
      {$t`${sourceName} will be merged into ${targetName}.`}
    </p>
    <Button variant="outline" size="sm" icon="i-mdi-swap-vertical" onclick={swap}>{$t`Swap`}</Button>
  </section>

  <section aria-labelledby="merge-result">
    <h2 id="merge-result" class="mb-2 text-sm font-medium text-muted-foreground">{$t`What you get`}</h2>
    <DictionaryEntry entry={plan.target} respectView={false} class="rounded bg-muted/80 p-4 wrap-anywhere dark:bg-muted/50" />
  </section>

  {#if wordConflicts.length}
    <section aria-labelledby="merge-choices" class="space-y-4">
      <h2 id="merge-choices" class="text-lg font-semibold">{$t`Different in the two`}</h2>
      {#if headwordsDiffer && onmakevariant}
        <div class="flex flex-wrap items-center gap-2 rounded-md border border-dashed px-3 py-2 text-sm">
          <span class="min-w-0 grow basis-60">{$t`Is one a form of the other, like a plural? Then keep both and link them.`}</span>
          <Button variant="outline" size="sm" onclick={onmakevariant}>{$t`Make ${sourceName} a variant`}</Button>
        </div>
      {/if}
      {#each wordConflicts as conflict (conflict.key)}
        <MergeChoice {conflict} {targetName} {sourceName} onchoose={(key, keep) => merge.choose(key, keep)} />
      {/each}
    </section>
  {/if}

  <section aria-labelledby="merge-meanings">
    <h2 id="merge-meanings" class="mb-2 text-lg font-semibold">{pt($t`Senses`, $t`Meanings`, view)}</h2>
    {#if !senses.length}
      <p class="text-muted-foreground">{pt($t`Neither entry has senses.`, $t`Neither word has meanings.`, view)}</p>
    {/if}
    <ol class="space-y-3" bind:this={list}>
      {#each senses as sense (sense.id)}
        {@const group = plan.groups.get(sense.id) ?? [sense.id]}
        {@const conflicts = plan.conflicts.filter(conflict => conflict.senseId === sense.id)}
        {@const alike = merge.alike.filter(pair => pair[0] === sense.id).map(([, id]) => senses.find(other => other.id === id)).filter(other => !!other)}
        <li class="rounded-lg border bg-card p-3" data-meaning={sense.id}>
          <div class="flex items-start gap-2">
            <h3 tabindex="-1" class="min-w-0 grow rounded font-medium wrap-anywhere outline-none focus-visible:ring-[3px] focus-visible:ring-ring/50">{nameOf(sense)}</h3>
            {#if group.length > 1}
              <Badge variant="secondary">{$plural(group.length, {one: '# combined', other: '# combined'})}</Badge>
            {:else}
              <Badge variant="outline">{$t`from ${origin(sense.id)}`}</Badge>
            {/if}
          </div>
          <MeaningSummary {sense} />

          {#each alike as other (other.id)}
            <div class="mt-3 flex flex-wrap items-center gap-2 rounded-md bg-primary/10 px-3 py-2 text-sm">
              <span class="min-w-0 grow basis-52 wrap-anywhere">{$t`Looks like the same as ${nameOf(other)}.`}</span>
              <Button size="sm" onclick={() => combine(sense, other)}>{$t`Combine`}</Button>
            </div>
          {/each}

          {#if conflicts.length}
            <div class="mt-3 space-y-4 border-t pt-3">
              {#each conflicts as conflict (conflict.key)}
                <MergeChoice {conflict} targetName={$t`first`} sourceName={$t`second`} onchoose={(key, keep) => merge.choose(key, keep)} />
              {/each}
            </div>
          {/if}

          {#if group.length > 1}
            <ul class="mt-3 space-y-1 border-t pt-2 text-sm">
              {#each group as id (id)}
                <li class="flex items-center gap-2">
                  <span class="min-w-0 grow wrap-anywhere">
                    {writingSystemService.viewFirstGlossOrDef(originals.get(id)!, view) || $t`Untitled`}
                    <span class="text-muted-foreground">{$t`from ${origin(id)}`}</span>
                  </span>
                  <Button variant="ghost" size="sm" onclick={() => separate(id)}
                    aria-label={$t`Separate ${writingSystemService.viewFirstGlossOrDef(originals.get(id)!, view) || $t`Untitled`}`}>{$t`Separate`}</Button>
                </li>
              {/each}
            </ul>
          {/if}

          {#if senses.length > 1}
            <DropdownMenu.Root>
              <DropdownMenu.Trigger>
                {#snippet child({props})}
                  <Button variant="ghost" size="sm" class="mt-2 -ms-2 text-muted-foreground" icon="i-mdi-link-plus" {...props}>{$t`Same as...`}</Button>
                {/snippet}
              </DropdownMenu.Trigger>
              <DropdownMenu.Content align="start" class="max-w-[min(24rem,90vw)]">
                {#each senses.filter(({id}) => id !== sense.id) as other (other.id)}
                  <DropdownMenu.Item class="min-h-11 wrap-anywhere whitespace-normal" onSelect={() => combine(sense, other)}>{nameOf(other)}</DropdownMenu.Item>
                {/each}
              </DropdownMenu.Content>
            </DropdownMenu.Root>
          {/if}
        </li>
      {/each}
    </ol>
  </section>

  {#if alsoKept.length || plan.linksBetween}
    <Collapsible.Root>
      <Collapsible.Trigger class="flex min-h-11 w-full items-center gap-2 rounded text-start text-sm font-medium">
        <Icon icon="i-mdi-link-variant" class="size-5 text-muted-foreground" />
        <span class="min-w-0 grow">{$t`Also moved: ${alsoKept.join(', ') || $t`nothing else`}`}</span>
        <Icon icon="i-mdi-chevron-down" class="size-5" />
      </Collapsible.Trigger>
      <Collapsible.Content class="space-y-1 pb-2 text-sm text-muted-foreground">
        <p>{$t`Links from other words to ${sourceName} will point to ${targetName}.`}</p>
        {#if plan.linksBetween}
          <p>{$t`The link between ${sourceName} and ${targetName} goes away.`}</p>
        {/if}
      </Collapsible.Content>
    </Collapsible.Root>
  {/if}
</div>
