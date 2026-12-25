<script lang="ts">
  import {Button} from '$lib/components/ui/button';
  import * as DropdownMenu from '$lib/components/ui/dropdown-menu';
  import type {IEntry, ISense} from '$lib/dotnet-types';
  import {cn} from '$lib/utils';
  import {useViewService} from '$lib/views/view-service.svelte';
  import {pt} from '$lib/views/view-text';
  import {useWritingSystemService} from '$project/data';
  import {t} from 'svelte-i18n-lingui';
  import {tick} from 'svelte';
  import MeaningSummary from './MeaningSummary.svelte';
  import MergeChoice from './MergeChoice.svelte';
  import {useMergeLabels} from './merge-labels';
  import type {MergeState} from './merge-state.svelte';

  /** Design A: a column for each word and a card for each meaning, after The Combine. Everything that dragging does is in a card's menu too. */
  const {merge, announce, onmakevariant}: {
    merge: MergeState;
    announce: (message: string) => void;
    onmakevariant?: () => void;
  } = $props();

  type Side = 'target' | 'source';
  const viewService = useViewService();
  const writingSystemService = useWritingSystemService();
  const labels = useMergeLabels();
  const view = $derived(viewService.currentView);
  const plan = $derived(merge.plan);
  const names = $derived<Record<Side, string>>({target: labels.word(merge.target), source: labels.word(merge.source)});
  const originals = $derived(new Map([...merge.target.senses, ...merge.source.senses].map(sense => [sense.id, sense])));
  const wordConflicts = $derived(plan.conflicts.filter(conflict => !conflict.senseId));
  const headwordsDiffer = $derived(wordConflicts.some(({field}) => field === 'lexemeForm' || field === 'citationForm'));
  const allSenses = $derived([...plan.target.senses, ...plan.source?.senses ?? []]);

  const glossOf = (sense: ISense) => writingSystemService.viewFirstGlossOrDef(sense, view) || $t`Untitled`;
  const isFromSource = (id: string) => merge.source.senses.some(sense => sense.id === id);

  let root = $state<HTMLElement>();
  async function focusCard(id: string) {
    await tick();
    root?.querySelector<HTMLElement>(`[data-card="${merge.groupOf(id)[0]}"]`)?.focus();
  }

  let dragged = $state<string>();
  let over = $state<string>();
  function startDrag(event: DragEvent, id: string) {
    dragged = id;
    event.dataTransfer?.setData('text/plain', id);
    if (event.dataTransfer) event.dataTransfer.effectAllowed = 'move';
  }
  function endDrag() {
    dragged = undefined;
    over = undefined;
  }
  function dragOver(event: DragEvent, place: string, allowed: boolean) {
    if (!dragged) return;
    event.stopPropagation();
    over = allowed ? place : undefined;
    if (allowed) event.preventDefault();
  }
  function drop(event: DragEvent, action: (id: string) => void) {
    event.preventDefault();
    event.stopPropagation();
    if (dragged) action(dragged);
    endDrag();
  }

  function move(id: string, to: Side) {
    merge.move(id, to);
    announce(merge.plan.source
      ? $t`Moved to ${names[to]}`
      : $t`Moved to ${names[to]}. ${names.source} is empty now and will be merged.`);
    void focusCard(id);
  }
  function combine(id: string, into: string) {
    merge.combine(id, into);
    announce($t`Combined`);
    void focusCard(id);
  }
  function separate(id: string) {
    merge.separate(id);
    announce($t`Separated`);
    void focusCard(id);
  }
  function moveAll() {
    merge.moveAll();
    announce($t`${names.source} is empty now and will be merged.`);
  }
</script>

{#snippet card(sense: ISense, side: Side)}
  {@const group = plan.groups.get(sense.id) ?? [sense.id]}
  {@const conflicts = plan.conflicts.filter(conflict => conflict.senseId === sense.id)}
  {@const alike = merge.alike.find(pair => pair.includes(sense.id))?.find(id => id !== sense.id)}
  {@const canCombine = !!dragged && dragged !== sense.id}
  <li>
    <article
      data-card={sense.id}
      tabindex="-1"
      aria-label={glossOf(sense)}
      draggable="true"
      ondragstart={(event) => startDrag(event, sense.id)}
      ondragend={endDrag}
      ondragover={(event) => dragOver(event, sense.id, canCombine)}
      ondrop={(event) => drop(event, id => combine(id, sense.id))}
      class={cn(
        'rounded-lg border bg-background p-3 shadow-sm outline-none focus-visible:ring-[3px] focus-visible:ring-ring/50 pointer:cursor-grab',
        dragged === sense.id && 'opacity-50',
        over === sense.id && 'border-primary ring-2 ring-primary',
      )}
    >
      <div class="flex items-start gap-1">
        <div class="min-w-0 grow"><MeaningSummary {sense} /></div>
        <DropdownMenu.Root>
          <DropdownMenu.Trigger>
            {#snippet child({props})}
              <Button variant="ghost" size="icon" class="-me-1.5 -mt-1.5" icon="i-mdi-dots-vertical" aria-label={$t`Options for ${glossOf(sense)}`} {...props} />
            {/snippet}
          </DropdownMenu.Trigger>
          <DropdownMenu.Content align="end" class="max-w-[min(24rem,90vw)]">
            {#if side === 'source'}
              <DropdownMenu.Item class="min-h-11" onSelect={() => move(sense.id, 'target')}>{$t`Move to ${names.target}`}</DropdownMenu.Item>
            {:else if group.every(isFromSource)}
              <DropdownMenu.Item class="min-h-11" onSelect={() => move(sense.id, 'source')}>{$t`Move back to ${names.source}`}</DropdownMenu.Item>
            {/if}
            {#if allSenses.length > 1}
              <DropdownMenu.Group>
                <DropdownMenu.GroupHeading>{$t`Combine with`}</DropdownMenu.GroupHeading>
                {#each allSenses.filter(({id}) => id !== sense.id) as other (other.id)}
                  <DropdownMenu.Item class="min-h-11 wrap-anywhere whitespace-normal" onSelect={() => combine(sense.id, other.id)}>
                    {glossOf(other)} <span class="text-muted-foreground">({plan.target.senses.includes(other) ? names.target : names.source})</span>
                  </DropdownMenu.Item>
                {/each}
              </DropdownMenu.Group>
            {/if}
          </DropdownMenu.Content>
        </DropdownMenu.Root>
      </div>

      {#if group.length === 1 && alike}
        {@const other = allSenses.find(({id}) => id === alike)}
        {#if other}
          <Button variant="outline" size="sm" class="mt-2 h-auto min-h-9 max-w-full py-1 whitespace-normal" onclick={() => merge.combinePair(sense.id, other.id)}>
            {$t`Same as "${glossOf(other)}"? Combine`}
          </Button>
        {/if}
      {/if}
      {#if group.length > 1}
        <ul class="mt-2 space-y-1 border-t pt-2 text-sm" aria-label={$t`Combined from`}>
          {#each group as id, i (id)}
            {@const original = originals.get(id)!}
            <li class="flex flex-wrap items-center gap-x-2">
              <span class="min-w-0 grow wrap-anywhere">{glossOf(original)} <span class="text-muted-foreground">({isFromSource(id) ? names.source : names.target})</span></span>
              {#if i > 0}
                <Button variant="ghost" size="xs" onclick={() => merge.putFirst(id)} aria-label={$t`Put ${glossOf(original)} first`}>{$t`Put first`}</Button>
              {/if}
              <Button variant="ghost" size="xs" onclick={() => separate(id)} aria-label={$t`Separate ${glossOf(original)}`}>{$t`Separate`}</Button>
            </li>
          {/each}
        </ul>
        {#if conflicts.length}
          <div class="mt-2 space-y-3 border-t pt-2">
            {#each conflicts as conflict (conflict.key)}
              <MergeChoice {conflict} targetName={$t`first`} sourceName={$t`second`} onchoose={(key, keep) => merge.choose(key, keep)} />
            {/each}
          </div>
        {/if}
      {/if}
    </article>
  </li>
{/snippet}

{#snippet column(side: Side, entry: IEntry, senses: ISense[])}
  <section
    aria-label={names[side]}
    ondragover={(event) => dragOver(event, side, side === 'target' || (!!dragged && merge.groupOf(dragged).every(isFromSource)))}
    ondrop={(event) => drop(event, id => move(id, side))}
    class={cn('flex min-w-0 flex-col gap-3 rounded-lg bg-muted/60 p-3', over === side && 'ring-2 ring-primary')}
  >
    <header class="flex flex-wrap items-start gap-2">
      <div class="min-w-0 grow">
        <h2 class="text-xl font-semibold wrap-anywhere">{labels.word(entry)}</h2>
        <p class="text-sm text-muted-foreground">
          {#if side === 'target'}
            {pt($t`This entry stays`, $t`This word stays`, view)}
          {:else if plan.source}
            {$t`Goes away once it has no meanings left`}
          {:else}
            {$t`Will be merged into ${names.target}`}
          {/if}
        </p>
      </div>
      {#if side === 'source' && plan.source}
        <Button size="sm" icon="i-mdi-arrow-collapse-left" class="max-md:w-full" onclick={moveAll}>{$t`Move all`}</Button>
      {/if}
    </header>
    <ul class="space-y-3">
      {#each senses as sense (sense.id)}
        {@render card(sense, side)}
      {/each}
    </ul>
    {#if !senses.length}
      <p class="rounded-lg border border-dashed p-4 text-center text-sm text-muted-foreground">
        {side === 'source'
          ? $t`Empty. Its notes, links and pictures go to ${names.target}. Drag a card here to keep ${names.source} after all.`
          : $t`No meanings yet`}
      </p>
    {/if}
  </section>
{/snippet}

<div class="mx-auto flex max-w-6xl flex-col gap-4" bind:this={root}>
  <div class="flex flex-wrap items-center gap-2">
    <p class="min-w-0 grow basis-60 text-sm text-muted-foreground">
      {$t`Move a meaning to the other word, or drop it on another meaning to combine the two. Each card's menu does the same.`}
    </p>
    <Button variant="outline" size="sm" icon="i-mdi-swap-horizontal" onclick={() => merge.swap()}>{$t`Swap`}</Button>
  </div>
  <div class="grid grid-cols-1 gap-4 md:grid-cols-2">
    {@render column('target', plan.target, plan.target.senses)}
    {@render column('source', plan.source ?? merge.source, plan.source?.senses ?? [])}
  </div>
  {#if wordConflicts.length}
    <section aria-labelledby="merge-word-choices" class="max-w-3xl space-y-4">
      <h2 id="merge-word-choices" class="text-lg font-semibold">{$t`Different in the two`}</h2>
      {#if headwordsDiffer && onmakevariant}
        <Button variant="outline" size="sm" onclick={onmakevariant}>{$t`Make ${names.source} a variant instead`}</Button>
      {/if}
      {#each wordConflicts as conflict (conflict.key)}
        <MergeChoice {conflict} targetName={names.target} sourceName={names.source} onchoose={(key, keep) => merge.choose(key, keep)} />
      {/each}
    </section>
  {/if}
</div>
