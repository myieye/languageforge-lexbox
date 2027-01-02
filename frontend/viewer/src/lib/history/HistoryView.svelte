<script lang="ts">
  import * as Dialog from '$lib/components/ui/dialog';
  import {plural, t} from 'svelte-i18n-lingui';
  import {useHistoryService} from '../services/history-service';
  import type {IActivityChangeInfo, IEntry, IHistoryLineItem, IVersionRestore} from '$lib/dotnet-types';
  import {useBackHandler} from '$lib/utils/back-handler.svelte';
  import ListItem from '$lib/components/ListItem.svelte';
  import {VList} from 'virtua/svelte';
  import {tick} from 'svelte';
  import {moveBetweenRows} from '$lib/utils/move-between-rows';
  import {FormatRelativeDate} from '$lib/components/ui/format';
  import ActivityItem from '$lib/activity/ActivityItem.svelte';
  import ChangeSummary from '$lib/activity/ChangeSummary.svelte';
  import {changeType, describeChange} from '$lib/activity/change-summary';
  import {changeTypeLabel} from '$lib/activity/change-labels';
  import {pt, tvt} from '$lib/views/view-text';
  import AuthorLabel from '$lib/activity/AuthorLabel.svelte';
  import KeptAfterMergeNote from '$lib/merge/KeptAfterMergeNote.svelte';
  import {RESTORED_VERSION_KEY, UNDONE_CHANGE_KEY} from '$lib/activity/utils';
  import {Button} from '$lib/components/ui/button';
  import {Icon} from '$lib/components/ui/icon';
  import {useViewService} from '$lib/views/view-service.svelte';
  import {useWritingSystemService} from '$project/data';
  import {deletedHistoryParts, historyParts, type HistoryPart} from './history-parts';
  import PartHistories from './PartHistories.svelte';
  import {useFeatures} from '$lib/services/feature-service';
  import RestoreNote from '$lib/restore/RestoreNote.svelte';
  import RestorePartButton from '$lib/restore/RestorePartButton.svelte';
  import RestoreVersion from '$lib/restore/RestoreVersion.svelte';
  import {resource} from 'runed';

  interface Props {
    id: string;
    open: boolean;
    selected?: {commitId: string, changeIndex: number};
    hideEntryActions?: boolean;
    /** Given for a word: its meanings and examples have a history of their own, and this leads to it */
    entry?: IEntry;
  }

  let {
    id,
    entry = undefined,
    hideEntryActions = false,
    open = $bindable(),
    selected = $bindable(undefined)
  }: Props = $props();

  useBackHandler({
    addToStack: () => open,
    onBack: () => open = false,
    key: 'history-view'
  });

  const viewService = useViewService();
  const writingSystemService = useWritingSystemService();
  const wsIds = $derived(writingSystemService.wsIds);
  const historyService = useHistoryService();
  const loadedDeletedParts = resource(
    () => open ? entry?.id : undefined,
    async (entryId) => entryId && historyService.loaded ? {entryId, parts: await historyService.getDeletedParts(entryId)} : undefined,
  );
  const deletedParts = $derived(open && entry && loadedDeletedParts.current?.entryId === entry.id
    ? deletedHistoryParts(loadedDeletedParts.current.parts, writingSystemService, viewService.currentView) : []);
  const parts = $derived(entry && open ? [...historyParts(entry, writingSystemService, viewService.currentView), ...deletedParts] : []);
  let choosing = $state(false);
  let part = $state.raw<HistoryPart>();
  const shownId = $derived(part?.id ?? id);
  let partsButton = $state<HTMLElement | null>(null);

  function showPart(chosen: HistoryPart | undefined) {
    choosing = false;
    selected = undefined;
    part = chosen;
  }
  function openParts() {
    if (parts.length === 1) showPart(parts[0]);
    else choosing = true;
  }
  function backFromParts() {
    if (part && parts.length > 1) {
      showPart(undefined);
      choosing = true;
      return;
    }
    if (part) showPart(undefined);
    choosing = false;
    void tick().then(() => partsButton?.focus());
  }
  useBackHandler({addToStack: () => open && (choosing || !!part), onBack: backFromParts, key: 'history-of-part'});

  let loading = $state(false);
  let history: IHistoryLineItem[] = $state([]);


  async function load() {
    loading = true;
    try {
      history = [];
      const loadedId = shownId;
      const loaded = await historyService.load(loadedId);
      if (loadedId !== shownId) return; // another part was opened meanwhile
      history = loaded;
      selected ??= history[0];
    } finally {
      loading = false;
    }
  }

  let list = $state<HTMLElement>();
  async function showUndo() {
    const loadedId = shownId;
    const loaded = await historyService.load(loadedId);
    if (!open || loadedId !== shownId) return;
    history = loaded;
    selected = loaded[0];
    await tick();
    list?.querySelector('button')?.focus(); // the button that was pressed is gone
  }

  // The dialog is about one object, so its own rows don't repeat its name. A link seen from its component does say
  // which complex form it belongs to.
  function own(row: IHistoryLineItem): boolean {
    return row.entityId === shownId || row.info.entry?.id === shownId;
  }
  function rowInfo(row: IHistoryLineItem): IActivityChangeInfo {
    if (row.entityId !== shownId) return row.info;
    // The names in info are today's. Here the first row says what the object was made with, or an edit of it seems to have changed nothing.
    if (describeChange(row.change).some(({kind}) => kind === 'create')) return {};
    return {...row.info, sense: undefined};
  }

  function reset() {
    reviewing = undefined;
    selected = undefined;
    history = [];
    choosing = false;
    part = undefined;
  }

  let record = $derived(history.find(h => h.commitId === selected?.commitId && h.changeIndex === selected.changeIndex));
  $effect(() => {
    if (open && shownId) {
      void load();
    }
    if (!open) reset();
  });

  const features = useFeatures();
  const restorable = $derived(features.write && record?.entityId === shownId ? record : undefined);
  const loadedPlans = resource(
    () => restorable,
    // not awaited together with the change: the buttons may come a moment later than that
    async (row, _, {signal}) => {
      if (!row) return;
      const plans = await historyService.getVersionRestores(row.commitId, row.entityId);
      signal.throwIfAborted(); // or a late answer replaces the one for the row that is selected by now
      return {row, ...plans};
    },
  );
  const plans = $derived(loadedPlans.current?.row === restorable ? loadedPlans.current : undefined);

  let reviewing = $state.raw<{row: IHistoryLineItem, plan: IVersionRestore}>();
  let restoring = $state(false);
  let restoringPart = $state(false);
  const restoreNoteId = $props.id();
  let undoButton = $state<HTMLElement | null>(null);
  let restoreButton = $state<HTMLElement | null>(null);
  function backToList() {
    if (restoring) return;
    const undo = reviewing?.plan.undo;
    reviewing = undefined;
    void tick().then(() => (undo ? undoButton : restoreButton)?.focus());
  }
  useBackHandler({addToStack: () => open && !!reviewing, onBack: backToList, key: 'restore-version'});
</script>

<Dialog.Root bind:open>
  <Dialog.DialogContent interactOutsideBehavior={loading || reviewing ? 'ignore' : 'close'}
                        onEscapeKeydown={(e) => {
                          if (!reviewing && !choosing && !part) return;
                          e.preventDefault();
                          if (reviewing) backToList();
                          else backFromParts();
                        }}
                        hideClose={restoring || restoringPart}
                        class="flex flex-col sm:min-h-[min(calc(100%-16px),30rem)] overflow-hidden w-[70rem]">
    {#if reviewing}
      <RestoreVersion {...reviewing} bind:restoring oncancel={backToList} onrestored={() => open = false} />
    {:else if choosing}
      <PartHistories {parts} onselect={showPart} onback={backFromParts} />
    {:else}
    <Dialog.DialogHeader>
      <Dialog.DialogTitle>{$t`History`}</Dialog.DialogTitle>
      {#if part}
        <Dialog.DialogDescription class="flex items-center gap-2">
          <Button variant="ghost" size="icon-sm" icon="i-mdi-arrow-left" title={$t`Back`} onclick={backFromParts} />
          <span class="min-w-0 wrap-break-word">{part.label} <bdi class="font-medium">{part.text}</bdi></span>
        </Dialog.DialogDescription>
      {:else if parts.length}
        <Button bind:ref={partsButton} variant="link" size="sm" class="self-start px-0 h-auto min-h-9 whitespace-normal text-start" onclick={openParts}>
          {pt($t`See history of senses and examples`, $t`See history of meanings and examples`, viewService.currentView)}
          {#if deletedParts.length}<span class="text-muted-foreground whitespace-nowrap">({$plural(deletedParts.length, {one: '# deleted', other: '# deleted'})})</span>{/if}
          <Icon icon="i-mdi-chevron-right" class="size-5 rtl:rotate-180" />
        </Button>
      {/if}
    </Dialog.DialogHeader>
    {#if !loading}
      <!-- On a phone the list sits above the change: beside it, a row has no room to say what changed -->
      <div class="grid gap-x-6 gap-y-3 grow overflow-hidden max-sm:grid-rows-[minmax(0,2fr)_minmax(0,3fr)] sm:grid-cols-[minmax(min-content,1fr)_minmax(min-content,2fr)]">
        <div bind:this={list} class="h-full overflow-hidden rounded-md">
          {#if !history || history.length === 0}
            <div class="p-4 text-center opacity-75">{$t`No history found`}</div>
          {:else}
            <VList data={history} role="grid" aria-label={$t`History`} onkeydown={moveBetweenRows} aria-rowcount={history.length}
                   getKey={row => `${row.commitId}_${row.changeIndex}`}
                   class="h-full p-0.5 md:pr-3 after:h-12 after:block !contain-content">
              {#snippet children(row, index)}
                <ListItem
                  aria-rowindex={index + 1}
                  onclick={() => selected = row}
                  class="mb-2"
                  selected={record === row}>
                  {#each describeChange(row.change, wsIds) as fact, i (i)}
                    <span class="line-clamp-2"><ChangeSummary {fact} info={rowInfo(row)} grouped={own(row)} /></span>
                  {:else}
                    <span>{pt($tvt(changeTypeLabel(changeType(row.change.change))), viewService.currentView)}</span>
                  {/each}
                  {#if row.metadata.extraMetadata[RESTORED_VERSION_KEY]}
                    <span class="flex items-center gap-1 text-sm"><Icon icon="i-mdi-restore" class="size-4 shrink-0" />{$t`Older version restored`}</span>
                  {:else if row.metadata.extraMetadata[UNDONE_CHANGE_KEY]}
                    <span class="flex items-center gap-1 text-sm"><Icon icon="i-mdi-undo" class="size-4 shrink-0" />{$t`Change undone`}</span>
                  {/if}
                  <KeptAfterMergeNote metadata={row.metadata} keptFrom={row.info.keptFrom} />
                  <div class="text-sm text-muted-foreground flex flex-wrap gap-x-2 justify-between">
                    <span>
                      <FormatRelativeDate date={row.timestamp}
                                          actualDateOptions={{ dateStyle: 'medium', timeStyle: 'short' }}/>
                    </span>
                    <AuthorLabel class="min-w-0" authorId={row.metadata.authorId} authorName={row.metadata.authorName} />
                  </div>
                </ListItem>
              {/snippet}
            </VList>
          {/if}
        </div>
        <div class="w-full min-h-0">
          {#if record}
            <ActivityItem activity={{...record, changes: [{entity: record.change, info: {keptFrom: record.info.keptFrom}}]}} {hideEntryActions} onundone={() => void showUndo()}/>
          {/if}
        </div>
      </div>
      {#if part?.isDeleted && features.write}
        {@const deletionSynced = !!history[0]?.metadata.extraMetadata['SyncDate']}
        <Dialog.DialogFooter class="items-center max-sm:flex-col max-sm:items-stretch">
          {#if deletionSynced}
            <RestoreNote id={restoreNoteId} part={{deletionSynced, wordDeleted: false}} class="text-muted-foreground" />
          {/if}
          <RestorePartButton partId={part.id} name={part.text} describedby={deletionSynced ? restoreNoteId : undefined} class="max-sm:w-full"
                             bind:restoring={restoringPart} onrestored={() => open = false} />
        </Dialog.DialogFooter>
      {:else if restorable}
        <!-- Keeps its height, so nothing moves when a button comes or goes with another row -->
        <Dialog.DialogFooter class="min-h-10 max-sm:flex-col">
          {#if plans?.undo}
            {@const plan = plans.undo}
            <Button bind:ref={undoButton} variant="secondary" icon="i-mdi-undo" class="max-sm:w-full h-auto min-h-10 whitespace-normal"
                    onclick={() => reviewing = {row: restorable, plan}}>{$t`Undo this change`}</Button>
          {/if}
          {#if plans?.restore}
            {@const plan = plans.restore}
            <Button bind:ref={restoreButton} variant="secondary" icon="i-mdi-restore" class="max-sm:w-full h-auto min-h-10 whitespace-normal"
                    onclick={() => reviewing = {row: restorable, plan}}>{$t`Restore this version`}</Button>
          {/if}
        </Dialog.DialogFooter>
      {/if}
    {/if}
    {/if}
  </Dialog.DialogContent>
</Dialog.Root>
