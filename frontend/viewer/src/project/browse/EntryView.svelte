<script lang="ts">
  import {initSaveOwnPart} from '$lib/entry-editor/own-part-saves';
  import {Icon} from '$lib/components/ui/icon';
  import EntryEditor from '$lib/entry-editor/object-editors/EntryEditor.svelte';
  import {resource, watch} from 'runed';
  import {SvelteMap} from 'svelte/reactivity';
  import {useMiniLcmApi} from '$lib/services/service-provider';
  import ViewPicker from './EditorViewOptions.svelte';
  import EntryMenu from './EntryMenu.svelte';
  import {ScrollArea} from '$lib/components/ui/scroll-area';
  import {cn} from '$lib/utils';
  import {useWritingSystemService} from '$project/data';
  import {t} from 'svelte-i18n-lingui';
  import {Toggle} from '$lib/components/ui/toggle';
  import {Button, XButton} from '$lib/components/ui/button';
  import type {IEntry} from '$lib/dotnet-types';
  import {copy, EntryPersistence} from '$lib/entry-editor/entry-persistence.svelte';
  import {createEntryOptions} from '$lib/create-entry-options';
  import {useProjectEventBus} from '$lib/services/event-bus';
  import {usePlatformFeaturesService} from '$lib/services/platform-features-service';
  import {findFirstTabbable} from '$lib/utils/tabbable';
  import {useFeatures} from '$lib/services/feature-service';
  import type {ReadonlyDeep} from 'type-fest';
  import DictionaryEntry from '$lib/components/dictionary/DictionaryEntry.svelte';
  import HomographNumber from '$lib/components/dictionary/HomographNumber.svelte';
  import * as Alert from '$lib/components/ui/alert';
  import {pt} from '$lib/views/view-text';
  import {formatNumber} from '$lib/components/ui/format';
  import {useViewService} from '$lib/views/view-service.svelte';
  import {useProjectStorage} from '$lib/storage/project-storage.svelte';
  import CommentDialog from '$lib/entry-editor/comments/CommentDialog.svelte';
  import {SubjectType} from '$lib/dotnet-types/generated-types/MiniLcm/Models/SubjectType';
  import type {IUserComment} from '$lib/dotnet-types/generated-types/MiniLcm/Models/IUserComment';
  import {ResizableHandle, ResizablePane, ResizablePaneGroup} from '$lib/components/ui/resizable';
  import {IsExtraLarge} from '$lib/hooks/is-extra-large.svelte';
  import ReadonlyChip from './ReadonlyChip.svelte';
  import ReviewBar, {type LastMarked} from '$project/review/ReviewBar.svelte';
  import {OpenWordReview, type Loaded} from '$project/review/open-word-review.svelte';
  import {useReviewsInUse} from '$project/review/reviews-in-use.svelte';
  import {ReviewState} from '$lib/dotnet-types';
  import {onDestroy} from 'svelte';

  type DictionaryPreviewMode = 'show' | 'hide' | 'sticky';

  const writingSystemService = useWritingSystemService();
  const eventBus = useProjectEventBus();
  const miniLcmApi = useMiniLcmApi();
  const features = useFeatures();
  const platform = usePlatformFeaturesService();
  const viewService = useViewService();
  const dictionaryPreviewStorage = useProjectStorage().dictionaryPreview;
  let {
    entryId,
    onClose,
    showClose = false,
    showComments = $bindable(false),
    step = undefined,
    reviewing = undefined,
  }: {
    entryId: string;
    onClose?: () => void;
    showClose?: boolean;
    showComments?: boolean;
    /** Previous and next in the word list. Left out when there is no list to step through. */
    step?: {to: (direction: 1 | -1) => void, can: (direction: 1 | -1) => boolean, place: () => {number: number, count: number} | undefined};
    /** Given while the list shows only words to review: what to do after marking one. */
    reviewing?: {next: () => void, open: (entryId: string) => void, left?: number};
  } = $props();

  // Reactive firewall:
  // When we delete the current entry, the resource gets retriggered with the same/deleted entryId
  // (due to parent updates/reactivity) and then getEntry returns undefined, so we lose the entry.
  // We want to keep the deleted entry in the view, so the user can optionally restore it.
  const dedupedEntryId = $derived(entryId);

  let editor = $state<EntryEditor>();

  // Loads the word together with what is known about its review, so that a mark never says more than what was on the screen
  const reviewsInUse = useReviewsInUse();
  const openWord = new OpenWordReview(() => miniLcmApi, () => !!features.reviews, () => reviewsInUse.current);
  onDestroy(() => openWord.destroy());
  initSaveOwnPart((save, after) => openWord.savingPart(save, after));

  const entryResource = resource(
    () => dedupedEntryId,
    async (id): Promise<IEntry | undefined> => {
      await editor?.commit();
      const loaded = await openWord.load(id);
      if (!openWord.show(loaded)) return entry;
      // The fetcher's return value is what sets entryResource.current, so we must NOT also
      // call entryResource.mutate() here or current gets set twice and reactivity double-fires.
      return snapshotEntry(loaded.entry);
    },
  );

  function snapshotEntry(entry: IEntry | undefined): IEntry | undefined {
    // IMMEDIATELY take a snapshot to ensure it doesn't get mutated by the editor before EntryPersistence gets it.
    // (dirty fields immediately push their current dirty value into the entry object, which can corrupt the update diff.)
    latestPersistedSnapshot = entry ? Object.freeze(copy(entry)) : undefined;
    deleted = !!entry?.deletedAt;
    return entry;
  }

  // For entry updates that arrive OUTSIDE the resource fetcher (event bus, restore), we must
  // push the new value into the resource ourselves via mutate().
  function setEntry(entry: IEntry | undefined): IEntry | undefined {
    snapshotEntry(entry);
    entryResource.mutate(entry);
    return entry;
  }

  eventBus.onEntryUpdated((id) => {
    if (id !== entryId) return;
    void reload(id);
  });

  async function reload(id: string) {
    showLoaded(id, await openWord.load(id));
  }

  function showLoaded(id: string, loaded: Loaded) {
    if (id !== entryId || !loaded.entry) return; // entryId may have changed mid-fetch
    if (openWord.show(loaded)) setEntry(loaded.entry);
  }

  eventBus.onEntryDeleted(id => {
    if (id === entryId) {
      deleted = true;
    }
  });

  async function restore() {
    if (!entry) return;
    const restoredEntry = await miniLcmApi.createEntry(entry, createEntryOptions.asIs);
    setEntry(restoredEntry);
  }

  let latestPersistedSnapshot = $state<ReadonlyDeep<IEntry>>();
  const entryPersistence = new EntryPersistence(() => latestPersistedSnapshot);
  const {onchange, ondelete} = entryPersistence.entryEditorProps;
  const entryEditorProps: typeof entryPersistence.entryEditorProps = {
    onchange: changed => openWord.saving(changed.entry, () => Promise.resolve(onchange?.(changed))),
    ondelete: removed => openWord.saving(removed.entry, () => Promise.resolve(ondelete?.(removed))),
  };
  let entry = $derived(entryResource.current ?? undefined);
  const bestHeadword = $derived(entry ? writingSystemService.viewBestHeadword(entry, viewService.currentView) : '');
  // Plain text for the title tooltip; the heading itself renders the homograph number as a <sub>
  const headwordTitle = $derived((entry && writingSystemService.viewBestHeadwordWithHomograph(entry, viewService.currentView)) || $t`Untitled`);
  // An edit typed into the outgoing entry after its commit can't be saved once the next entry arrives
  const switchingEntry = $derived(entryResource.loading && entry?.id !== entryId);
  const dictionaryPreview: DictionaryPreviewMode = $derived(
    isDictionaryPreviewMode(dictionaryPreviewStorage.current) ? dictionaryPreviewStorage.current : 'show'
  );
  function isDictionaryPreviewMode(value: string): value is DictionaryPreviewMode {
    return value === 'show' || value === 'hide' || value === 'sticky';
  }
  const sticky = $derived(dictionaryPreview === 'sticky');

  let deleted = $state(false);

  const canReview = $derived(!!features.reviews && !!features.write && !deleted);
  let reviewBar = $state<ReviewBar>();
  // The word can be on the screen before the project says that it has reviews, or before somebody's first mark
  watch(() => features.reviews && reviewsInUse.current && !!entry && !openWord.review, missing => {
    if (missing) void reload(entryId);
  });

  let lastMarked = $state.raw<LastMarked>();
  async function reviewedAt(id: string): Promise<string | undefined> {
    return (await miniLcmApi.getEntryReviews([id]))[0]?.reviewedAt;
  }
  async function markReviewed() {
    const marked = {id: entryId, headword: bestHeadword || $t`Untitled`};
    if (entry?.id !== marked.id) return;
    reviewsInUse.marked(); // before, so the bar can also say why a word wasn't marked
    if (!await openWord.mark(() => editor?.commit(), loaded => showLoaded(marked.id, loaded))) return;
    lastMarked = {...marked, reviewedAt: await reviewedAt(marked.id)};
    if (entryId !== marked.id) return;
    await reload(marked.id);
    if (entryId === marked.id) reviewing?.next();
  }

  async function removeReviewMark(id: string, undo = false) {
    // Undo doesn't take away what somebody else marked since
    const isNewer = id === lastMarked?.id && await reviewedAt(id) !== lastMarked.reviewedAt;
    if (!isNewer || !undo) await miniLcmApi.removeReviewMark(id);
    if (lastMarked?.id === id) lastMarked = undefined;
    if (id === entryId) openWord.settle();
    if (id === entryId) await reload(id);
    else reviewing?.open(id);
  }
  const commentDrafts = new SvelteMap<string, string>();
  const showCommentDialog = $derived(showComments && features.comments);

  const entryUnreadResource = resource(
    () => (features.comments ? dedupedEntryId : undefined),
    async (id): Promise<IUserComment[]> => {
      if (!id) return [];
      return miniLcmApi.getUnreadCommentsForSubject(SubjectType.Entry, id);
    },
    {initialValue: [] satisfies IUserComment[]},
  );
  const entryUnreadCount = $derived(entryUnreadResource.current.length);

  watch(
    () => showCommentDialog,
    (isOpen) => {
      if (isOpen && features.comments) void entryUnreadResource.refetch();
    },
  );

  // Keep this entry's unread indicator live when comments arrive via sync
  eventBus.onCommentsChanged(() => {
    if (features.comments) void entryUnreadResource.refetch();
  });

  // Entry and comments share the space instead of the comments floating over the entry:
  // side by side once there's room, stacked below xl.
  const commentsDirection = $derived(IsExtraLarge.value ? 'horizontal' : 'vertical');
  const commentsLayout = $derived(IsExtraLarge.value ? [65, 35] as const : [55, 45] as const);
  let entryPane = $state<ResizablePane>();
  let commentsPane = $state<ResizablePane>();

  const loadedEntryId = $derived(entry?.id);
  let entryScrollViewportRef: HTMLElement | null = $state(null);
  let editorRef: HTMLElement | null = $state(null);
  let stepButtons = $state<HTMLElement>();
  watch([() => [loadedEntryId, entryScrollViewportRef, editorRef, platform.features.hasHardwareKeyboard]], () => {
    entryScrollViewportRef?.scrollTo({ top: 0, left: 0 });
    // Pressed again, a Next button without the focus would type into the word instead
    if (platform.features.hasHardwareKeyboard && !stepButtons?.contains(document.activeElement) && !reviewBar?.hasFocus()) findFirstTabbable(editorRef)?.focus();
  });
</script>

{#snippet preview(entry: IEntry)}
  <div class="md:pb-3">
    <DictionaryEntry {entry} showLinks class={cn('rounded bg-muted/80 dark:bg-muted/50 p-4')}>
      {#snippet actions()}
        <Toggle bind:pressed={() => sticky, (value) => void dictionaryPreviewStorage.set(value ? 'sticky' : 'show')}
          aria-label={$t`Toggle pinned`} class="aspect-square" size="sm">
          <Icon icon="i-mdi-pin-outline" class="size-5" />
        </Toggle>
      {/snippet}
    </DictionaryEntry>
  </div>
{/snippet}

<div class="h-full flex flex-col relative">
  {#if entry}
    <header>
      <div class="max-md:p-2 md:mb-4 flex justify-between">
        {#if showClose && onClose}
          <XButton onclick={onClose} size="icon" />
        {/if}
        <!-- flex-1 truncates a long unbreakable headword so it can't push the actions off screen. -->
        <h2
          class="ml-4 text-2xl font-semibold mb-2 min-w-0 flex-1 truncate max-md:text-center"
          title={headwordTitle}>
          {#if bestHeadword}{bestHeadword}<HomographNumber homographNumber={entry.homographNumber} />{:else}{headwordTitle}{/if}
        </h2>
        <div class="flex shrink-0">
          <ReadonlyChip />
          {#if step}
            {@const previous = pt($t`Previous entry`, $t`Previous word`, viewService.currentView)}
            {@const next = pt($t`Next entry`, $t`Next word`, viewService.currentView)}
            <!-- Up and down, as in the list, so there is nothing to mirror in a right-to-left interface.
                 aria-disabled keeps the focus on the button at the end of the list. -->
            {@const place = step.place()}
            <div class="flex items-center max-md:flex-col-reverse">
              <!-- Read out after a step. Under the buttons on a phone, where the title needs the width. -->
              <span class="px-1 text-xs text-muted-foreground tabular-nums whitespace-nowrap max-md:min-h-4" aria-live="polite" data-testid="place-in-list">
                {#if place}{$t`${formatNumber(place.number)} of ${formatNumber(place.count)}`}{/if}
              </span>
              <div class="flex" bind:this={stepButtons}>
                <Button variant="ghost" size="icon" icon="i-mdi-chevron-up" title={previous} aria-label={previous} aria-keyshortcuts="Alt+PageUp"
                  aria-disabled={!step.can(-1)} class="aria-disabled:opacity-50" onclick={() => step.to(-1)} />
                <Button variant="ghost" size="icon" icon="i-mdi-chevron-down" title={next} aria-label={next} aria-keyshortcuts="Alt+PageDown"
                  aria-disabled={!step.can(1)} class="aria-disabled:opacity-50" onclick={() => step.to(1)} />
              </div>
            </div>
          {/if}
          {#if features.comments}
            <div class="relative">
              <Button
                variant="ghost"
                size="icon"
                icon={showCommentDialog ? 'i-mdi-comment-text' : 'i-mdi-comment-text-outline'}
                aria-pressed={showCommentDialog}
                aria-label={entryUnreadCount > 0
                  ? $t`Comments, ${entryUnreadCount} unread`
                  : $t`Comments`}
                onclick={() => showComments = !showComments}
              />
              {#if entryUnreadCount > 0}
                <span
                  class="pointer-events-none absolute top-1.5 right-1.5 size-2 rounded-full bg-primary ring-2 ring-background"
                  aria-hidden="true"
                ></span>
              {/if}
            </div>
          {/if}
          <ViewPicker bind:dictionaryPreview={() => dictionaryPreview, (v) => void dictionaryPreviewStorage.set(v)} />
          <EntryMenu {entry} review={canReview && entry.id === entryId
            ? {reviewed: openWord.review?.state === ReviewState.Reviewed, mark: () => void markReviewed(), remove: () => void removeReviewMark(entryId)}
            : undefined} />
        </div>
      </div>
      {#if deleted}
        {@const entity = pt($t`entry`, $t`word`, viewService.currentView)}
        <div class="mb-2 px-2">
          <Alert.Root variant="destructive">
            <Alert.Description class="flex justify-between items-center">
              <span class="inline-flex gap-2">
                <Icon icon="i-mdi-alert-circle" class="size-5" />
                {$t`This ${entity} was deleted`}
              </span>
              {#if features.write}
                <Button size="sm" variant="secondary" onclick={() => restore()}>
                  {$t`Restore`}
                </Button>
              {/if}
            </Alert.Description>
          </Alert.Root>
        </div>
      {/if}
      {#if features.reviews && reviewsInUse.current && openWord.review}
        <ReviewBar bind:this={reviewBar}
          {openWord}
          ready={!switchingEntry}
          {canReview}
          {lastMarked}
          left={reviewing?.left}
          onMark={markReviewed}
          onUndo={id => removeReviewMark(id, true)} />
      {/if}
    </header>
    <!-- The entry pane always renders; only the comments pane comes and goes, so opening or
         closing comments never re-creates the editor (same reason MasterDetailView keeps its
         master pane mounted while the detail toggles). -->
    <ResizablePaneGroup direction={commentsDirection} class="flex min-h-0 grow">
      <ResizablePane
        bind:this={entryPane}
        defaultSize={commentsLayout[0]}
        minSize={25}
        class="flex min-h-0 min-w-0 flex-col"
      >
        {#if dictionaryPreview === 'sticky'}
          <div class="shrink-0 md:px-2">
            {@render preview(entry)}
          </div>
        {/if}
        <ScrollArea bind:viewportRef={entryScrollViewportRef} class={cn('min-w-0 grow md:pr-2')}>
          {#if dictionaryPreview === 'show'}
            <div class="md:pl-2">
              {@render preview(entry)}
            </div>
          {/if}
          <div class="max-md:p-2 md:pt-1 md:pb-2 md:px-2" inert={switchingEntry}>
            {#key entry.id}
              <EntryEditor
                bind:this={editor}
                bind:ref={editorRef}
                bind:entry
                readonly={!features.write || deleted}
                {...entryEditorProps} />
            {/key}
          </div>
        </ScrollArea>
      </ResizablePane>
      {#if showCommentDialog}
        <ResizableHandle
          withHandle
          variant={commentsDirection === 'vertical' ? 'grab-bar' : 'divider'}
          leftPane={entryPane}
          rightPane={commentsPane}
          resetTo={commentsLayout}
          class="my-2 data-[direction=vertical]:my-0"
        />
        <ResizablePane
          bind:this={commentsPane}
          defaultSize={commentsLayout[1]}
          minSize={20}
          class="flex min-h-0 min-w-0 flex-col"
        >
          <!-- Another word, another panel: a comment started for one word must not end up on the next. -->
          {#key entry.id}
            {@const draftId = entry.id}
            <CommentDialog
              bind:open={() => showCommentDialog, (v) => showComments = v}
              subjectType={SubjectType.Entry}
              subjectId={entry.id}
              unreadComments={entryUnreadResource.current}
              bind:newThreadText={() => commentDrafts.get(draftId) ?? '', (text) => commentDrafts.set(draftId, text)}
              onUnreadCommentsChange={(comments) => entryUnreadResource.mutate(comments)}
              class={commentsDirection === 'vertical' ? 'rounded-none border-0 shadow-none' : undefined}
            />
          {/key}
        </ResizablePane>
      {/if}
    </ResizablePaneGroup>
  {/if}
  {#if entryResource.loading && entryResource.current?.id !== entryId}
    <!-- Hidden for its first 300ms, so a fast load never flashes it; gone the moment the entry arrives -->
    <div class="absolute inset-0 opacity-50 bg-background z-10 animate-in fade-in delay-300 fill-mode-both">
      <Icon icon="i-mdi-loading" class="absolute inset-0 animate-spin m-auto size-12"></Icon>
    </div>
  {/if}
</div>
