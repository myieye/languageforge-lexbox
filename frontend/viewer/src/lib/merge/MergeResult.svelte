<script lang="ts">
  import DictionaryEntry from '$lib/components/dictionary/DictionaryEntry.svelte';
  import {Badge} from '$lib/components/ui/badge';
  import {Button} from '$lib/components/ui/button';
  import * as Collapsible from '$lib/components/ui/collapsible';
  import * as DropdownMenu from '$lib/components/ui/dropdown-menu';
  import {Icon} from '$lib/components/ui/icon';
  import type {ICustomFieldDefinition, ISense} from '$lib/dotnet-types';
  import {senseNumbers} from '$lib/entry-editor/sense-numbers';
  import {useViewService} from '$lib/views/view-service.svelte';
  import {pt} from '$lib/views/view-text';
  import {asString, useWritingSystemService} from '$project/data';
  import {tick} from 'svelte';
  import {plural, t} from 'svelte-i18n-lingui';
  import MeaningSummary from './MeaningSummary.svelte';
  import MergeChoice from './MergeChoice.svelte';
  import {useMergeLabels} from './merge-labels';
  import type {MergeConflict} from './merge-plan';
  import type {MergeState} from './merge-state.svelte';

  /** The merged word as it will be, with a choice wherever the two differ. */
  const {merge, isFieldWorksProject, announce}: {
    merge: MergeState;
    isFieldWorksProject: boolean;
    announce: (message: string) => void;
  } = $props();

  const viewService = useViewService();
  const writingSystemService = useWritingSystemService();
  const labels = useMergeLabels();
  const view = $derived(viewService.currentView);
  const plan = $derived(merge.plan);
  const targetName = $derived(labels.word(merge.target));
  const sourceName = $derived(labels.word(merge.source));
  const wordConflicts = $derived(plan.conflicts.filter(conflict => !conflict.senseId));
  const senses = $derived(plan.result.senses);
  const numbers = $derived(senseNumbers(senses));
  const originals = $derived(new Map([...merge.target.senses, ...merge.source.senses].map(sense => [sense.id, sense])));

  const meaning = $derived(pt($t`Sense`, $t`Meaning`, view));
  function nameOf(sense: ISense): string {
    const number = numbers[senses.findIndex(({id}) => id === sense.id)];
    const text = writingSystemService.viewFirstGlossOrDef(sense, view);
    return [`${meaning} ${number}`, text].filter(Boolean).join(': ');
  }
  function origin(id: string): string {
    return merge.source.senses.some(sense => sense.id === id) ? sourceName : targetName;
  }

  const hidesGrammar = $derived(isFieldWorksProject && [...plan.groups.values()].some(ids => ids.length > 1));

  function labelsOf(fields: ICustomFieldDefinition[]): string {
    return fields.map(({label}) => label).join(', ');
  }

  /** What to call the two values of a combined meaning */
  function names(conflict: MergeConflict, group: string[]): {targetName: string; sourceName: string} {
    const goes = conflict.key.slice('sense:'.length, conflict.key.indexOf('|'));
    if (group.length > 2) return {targetName: $t`The ones before it`, sourceName: glossOf(goes)};
    const [first, second] = [origin(group[0]), origin(goes)];
    return first === second ? {targetName: glossOf(group[0]), sourceName: glossOf(goes)} : {targetName: first, sourceName: second};
  }
  function glossOf(id: string): string {
    return writingSystemService.viewFirstGlossOrDef(originals.get(id)!, view) || $t`Untitled`;
  }

  /** The texts that the dictionary preview leaves out */
  const otherTexts = $derived([
    ...(['literalMeaning', 'note'] as const).flatMap(field =>
      Object.entries(plan.result[field]).map(([wsId, text]) => ({field, customFieldId: undefined, wsId, text: asString(text)})).filter(({text}) => text)),
    ...labels.customTexts(plan.result),
  ]);

  function showChoice(key: string) {
    const choice = document.querySelector(`[data-merge-choice="${CSS.escape(key)}"]`);
    choice?.scrollIntoView({block: 'center'});
    choice?.querySelector<HTMLElement>('[role=radio][data-state=checked]')?.focus({preventScroll: true});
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
    if (top) announce($t`Joined: ${nameOf(top)}`);
    void focusMeaning(a.id);
  }
  function separate(id: string) {
    merge.separate(id);
    announce($t`Separated`);
    void focusMeaning(id);
  }
  function swap() {
    merge.swap();
    announce($t`${labels.word(merge.target)} stays. ${labels.word(merge.source)} becomes part of it.`);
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
      {$t`${targetName} stays. ${sourceName} becomes part of it.`}
    </p>
    <Button variant="outline" size="sm" class="max-md:min-h-11" icon="i-mdi-swap-vertical" onclick={swap}>{pt($t`Keep the other entry`, $t`Keep the other word`, view)}</Button>
  </section>

  <section aria-labelledby="merge-result">
    <h2 id="merge-result" class="mb-2 text-sm font-medium text-muted-foreground">{$t`After the merge`}</h2>
    <div class="space-y-2 rounded bg-muted/80 p-4 wrap-anywhere dark:bg-muted/50" data-testid="merge-preview">
      <DictionaryEntry entry={plan.result} respectView={false} showSemanticDomains />
      {#each otherTexts as {field, customFieldId, wsId, text} (`${field}|${customFieldId}|${wsId}`)}
        <p class="text-sm"><span class="text-muted-foreground">{labels.field({field, customFieldId})}</span> <span lang={wsId} dir={labels.direction(wsId)} data-ws={wsId}>{text}</span></p>
      {/each}
    </div>
  </section>

  {#if wordConflicts.length}
    <section aria-labelledby="merge-choices" class="space-y-4">
      <h2 id="merge-choices" class="text-lg font-semibold">{$t`Different in the two`}</h2>
      {#each wordConflicts as conflict (conflict.key)}
        <MergeChoice {conflict} {targetName} {sourceName} keptAsAllomorph={plan.keptAsAllomorph.includes(conflict)} onchoose={(key, keep) => merge.choose(key, keep)} />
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
              <Badge variant="secondary">{$plural(group.length, {one: '# joined', other: '# joined'})}</Badge>
            {:else}
              <Badge variant="outline" class="max-w-1/2 shrink text-start whitespace-normal wrap-anywhere">{$t`from ${origin(sense.id)}`}</Badge>
            {/if}
          </div>
          <MeaningSummary {sense} />

          {#each alike as other (other.id)}
            <div class="mt-3 flex flex-wrap items-center gap-2 rounded-md bg-primary/10 px-3 py-2 text-sm">
              <span class="min-w-0 grow basis-52 wrap-anywhere">{$t`Looks like the same as ${nameOf(other)}.`}</span>
              <Button size="sm" class="max-md:min-h-11" onclick={() => combine(sense, other)}>{$t`Join them`}</Button>
            </div>
          {/each}

          {#if conflicts.length}
            <div class="mt-3 space-y-4 border-t pt-3">
              {#each conflicts as conflict (conflict.key)}
                <MergeChoice {conflict} {...names(conflict, group)} onchoose={(key, keep) => merge.choose(key, keep)} />
              {/each}
            </div>
          {/if}

          {#if group.length > 1}
            <ul class="mt-3 space-y-1 border-t pt-2 text-sm">
              {#each group as id (id)}
                <li class="flex items-center gap-2">
                  <span class="min-w-0 grow wrap-anywhere">
                    {glossOf(id)}
                    <span class="text-muted-foreground">{$t`from ${origin(id)}`}</span>
                  </span>
                  <Button variant="ghost" size="sm" class="max-md:min-h-11" onclick={() => separate(id)}
                    aria-label={$t`Separate ${glossOf(id)}`}>{$t`Separate`}</Button>
                </li>
              {/each}
            </ul>
          {/if}

          {#if senses.length > 1}
            <DropdownMenu.Root>
              <DropdownMenu.Trigger>
                {#snippet child({props})}
                  <Button variant="ghost" size="sm" class="mt-2 -ms-2 h-auto min-h-9 max-md:min-h-11 whitespace-normal text-start text-muted-foreground" icon="i-mdi-link-plus" {...props}>{pt($t`Join with another sense`, $t`Join with another meaning`, view)}</Button>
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

  {#if alsoKept.length}
    <Collapsible.Root>
      <Collapsible.Trigger class="group flex min-h-11 w-full items-center gap-2 rounded text-start text-sm font-medium">
        <Icon icon="i-mdi-link-variant" class="size-5 text-muted-foreground" />
        <span class="min-w-0 grow">{$t`Also moved: ${alsoKept.join(', ')}`}</span>
        <Icon icon="i-mdi-chevron-down" class="size-5 transition-transform group-data-[state=open]:rotate-180" />
      </Collapsible.Trigger>
      <Collapsible.Content class="pb-2 text-sm text-muted-foreground">
        <p>{$t`Links from other words to ${sourceName} will point to ${targetName}.`}</p>
      </Collapsible.Content>
    </Collapsible.Root>
  {/if}

  {#if plan.notShown.joined.length || plan.notShown.single.length || hidesGrammar}
    <div class="space-y-1 text-sm text-muted-foreground wrap-anywhere" data-testid="merge-not-shown">
      {#if plan.notShown.joined.length}
        <p>{$t`Kept, but not shown here: ${labelsOf(plan.notShown.joined)}`}</p>
      {/if}
      {#if plan.notShown.single.length}
        <p>{$t`Not shown here: ${labelsOf(plan.notShown.single)}. If both have a value, only that of ${targetName} is kept.`}</p>
      {/if}
      {#if hidesGrammar}
        <p>{pt($t`Not shown here: status, sense type and grammatical details of the joined senses, such as the inflection class. If more than one has a value, only that of the first is kept.`,
          $t`Not shown here: status, type and grammatical details of the joined meanings, such as the inflection class. If more than one has a value, only that of the first is kept.`, view)}</p>
      {/if}
    </div>
  {/if}

  {#if plan.keptAsAllomorph.length}
    <p class="text-sm text-muted-foreground wrap-anywhere" data-testid="merge-allomorph">{$t`Kept as an allomorph: ${plan.keptAsAllomorph.map(conflict => labels.notChosen(conflict).text).join(' / ')}`}</p>
  {/if}

  {#if plan.dropped.length || plan.lostFormatting.length || plan.linksBetween}
    <section aria-labelledby="merge-lost">
      <h2 id="merge-lost" tabindex="-1" class="mb-2 rounded text-lg font-semibold outline-none focus-visible:ring-[3px] focus-visible:ring-ring/50">{$t`Will be lost`}</h2>
      <ul class="divide-y rounded-lg border text-sm" data-testid="merge-lost">
        {#each plan.dropped as conflict (conflict.key)}
          {@const lost = labels.notChosen(conflict)}
          <li class="flex items-center gap-2 px-3 py-2">
            <span class="min-w-0 grow wrap-anywhere">
              <span class="text-muted-foreground">{[labels.field(conflict), labels.writingSystem(lost.wsId)].filter(Boolean).join(' · ')}</span>
              <span class="line-through decoration-destructive" lang={lost.wsId} dir={labels.direction(lost.wsId)} data-ws={lost.wsId}>{lost.text}</span>
            </span>
            <Button variant="ghost" size="sm" class="max-md:min-h-11" onclick={() => showChoice(conflict.key)} aria-label={$t`Change ${labels.field(conflict)}`}>{$t`Change`}</Button>
          </li>
        {/each}
        {#each plan.lostFormatting as {key, field, customFieldId, wsId, text} (key)}
          <li class="px-3 py-2 wrap-anywhere" data-testid="merge-lost-formatting">
            <span class="text-muted-foreground">{[labels.field({field, customFieldId}), labels.writingSystem(wsId)].join(' · ')}</span>
            {$t`The formatting of "${text}", such as bold or color`}
          </li>
        {/each}
        {#if plan.linksBetween}
          <li class="px-3 py-2 wrap-anywhere">{$t`The link between ${sourceName} and ${targetName}`}</li>
        {/if}
      </ul>
    </section>
  {/if}
</div>
