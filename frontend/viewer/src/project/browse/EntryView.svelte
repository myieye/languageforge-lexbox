<script lang="ts">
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
  import {copy} from '$lib/entry-editor/copy';
  import {EntryPersistence} from '$lib/entry-editor/entry-persistence.svelte';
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
  import {useViewService} from '$lib/views/view-service.svelte';
  import MergedEntryAlert from '$lib/merge/MergedEntryAlert.svelte';
  import {findMergedInto, useMergeUndo} from '$lib/merge/merge-undo.svelte';
  import {useSaveHandler} from '$lib/services/save-event-service.svelte';
  import {useAddedMeanings} from '$lib/entry-editor/added-meanings.svelte';
  import {firstTruthy} from '$lib/utils';
  import {useProjectStorage} from '$lib/storage/project-storage.svelte';
  import CommentDialog from '$lib/entry-editor/comments/CommentDialog.svelte';
  import {SubjectType} from '$lib/dotnet-types/generated-types/MiniLcm/Models/SubjectType';
  import type {IUserComment} from '$lib/dotnet-types/generated-types/MiniLcm/Models/IUserComment';
  import {ResizableHandle, ResizablePane, ResizablePaneGroup} from '$lib/components/ui/resizable';
  import {IsExtraLarge} from '$lib/hooks/is-extra-large.svelte';
  import ReadonlyChip from './ReadonlyChip.svelte';

  type DictionaryPreviewMode = 'show' | 'hide' | 'sticky';

  const writingSystemService = useWritingSystemService();
  const eventBus = useProjectEventBus();
  const miniLcmApi = useMiniLcmApi();
  const features = useFeatures();
  const platform = usePlatformFeaturesService();
  const viewService = useViewService();
  const mergeUndo = useMergeUndo();
  const saveHandler = useSaveHandler();
  const addedMeanings = useAddedMeanings();
  const dictionaryPreviewStorage = useProjectStorage().dictionaryPreview;
  let {
    entryId,
    onClose,
    showClose = false,
    showComments = $bindable(false),
  }: {
    entryId: string;
    onClose?: () => void;
    showClose?: boolean;
    showComments?: boolean;
  } = $props();

  // Reactive firewall:
  // When we delete the current entry, the resource gets retriggered with the same/deleted entryId
  // (due to parent updates/reactivity) and then getEntry returns undefined, so we lose the entry.
  // We want to keep the deleted entry in the view, so the user can optionally restore it.
  const dedupedEntryId = $derived(entryId);

  let editor = $state<EntryEditor>();

  const entryResource = resource(
    () => dedupedEntryId,
    async (id) => {
      await editor?.commit();
      const entry = await miniLcmApi.getEntry(id);
      if (!entry) void findMergedInto(miniLcmApi, id).then(merged => {
        if (id === entryId && !entryResource.current) mergedInto = merged;
      });
      // The fetcher's return value is what sets entryResource.current, so we must NOT also
      // call entryResource.mutate() here or current gets set twice and reactivity double-fires.
      return snapshotEntry(entry);
    },
  );

  function snapshotEntry(entry: IEntry | undefined): IEntry | undefined {
    // IMMEDIATELY take a snapshot to ensure it doesn't get mutated by the editor before EntryPersistence gets it.
    // (dirty fields immediately push their current dirty value into the entry object, which can corrupt the update diff.)
    latestPersistedSnapshot = entry ? Object.freeze(copy(entry)) : undefined;
    deleted = !!entry?.deletedAt;
    mergedInto = undefined;
    unsavedEdit = false;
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
    if (id !== entryId || undoingMergeOf.get(id) === 'saving') return;
    void miniLcmApi.getEntry(id).then(async refreshed => {
      if (id !== entryId || undoingMergeOf.get(id) === 'saving') return; // both may have changed mid-fetch
      if (!refreshed) return onGone(id);
      // Someone else undid the merge
      const typed = takeUnsavedEdit();
      if (typed) refreshed = await saveHandler.handleSave(() => miniLcmApi.updateEntry(typed.before, typed.after));
      if (id === entryId) setEntry(refreshed);
    });
  });

  eventBus.onEntryDeleted(id => {
    if (id === entryId) void onGone(id);
  });

  /** From here on nothing is saved, and the page says what happened */
  async function onGone(id: string) {
    deleted = true;
    checkingMerge = true;
    try {
      // What was typed but not saved is kept on the page, and mentioned
      await editor?.commit();
      const merged = await findMergedInto(miniLcmApi, id);
      if (id === entryId && deleted) mergedInto = merged;
    } finally {
      checkingMerge = false;
    }
  }

  /** What was typed when the entry was merged already */
  function takeUnsavedEdit(): {before: IEntry, after: IEntry} | undefined {
    if (!unsavedEdit || !entry || !latestPersistedSnapshot) return undefined;
    unsavedEdit = false;
    return {before: latestPersistedSnapshot as IEntry, after: $state.snapshot(entry)};
  }

  // The word is back before all of the text is. Typed in then, that text would be replaced.
  const undoingMergeOf = new SvelteMap<string, 'saving' | 'loading'>();
  async function undoMerge() {
    const id = entryId;
    const typed = takeUnsavedEdit();
    undoingMergeOf.set(id, 'saving');
    try {
      await mergeUndo.undo(id);
      if (typed) await saveHandler.handleSave(() => miniLcmApi.updateEntry(typed.before, typed.after));
      undoingMergeOf.set(id, 'loading');
      const restored = await miniLcmApi.getEntry(id);
      if (id === entryId) setEntry(restored);
    } catch (e) {
      unsavedEdit = !!typed;
      throw e;
    } finally {
      undoingMergeOf.delete(id);
    }
  }

  async function restore() {
    if (!entry) return;
    const restoredEntry = await miniLcmApi.createEntry(entry, createEntryOptions.asIs);
    setEntry(restoredEntry);
  }

  let latestPersistedSnapshot = $state<ReadonlyDeep<IEntry>>();
  const entryPersistence = new EntryPersistence(() => latestPersistedSnapshot);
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
  let checkingMerge = $state(false);
  /** Set when this word doesn't exist because it was merged into another one */
  let mergedInto = $state.raw<{entry?: IEntry}>();
  let unsavedEdit = $state(false);
  const entryEditorProps = {
    ...entryPersistence.entryEditorProps,
    onchange: (changed: {entry: IEntry}) => {
      if (deleted) unsavedEdit = true;
      else entryPersistence.entryEditorProps.onchange?.(changed);
    },
  };
  // A comment on a merged word would go to the other one without a word about it
  const showCommentDialog = $derived(showComments && features.comments && !mergedInto);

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
  watch([() => [loadedEntryId, entryScrollViewportRef, editorRef, platform.features.hasHardwareKeyboard]], () => {
    entryScrollViewportRef?.scrollTo({ top: 0, left: 0 });
    if (platform.features.hasHardwareKeyboard) findFirstTabbable(editorRef)?.focus();
  });

  const senseIdToShow = $derived(addedMeanings.toShow?.entryId === entry?.id ? addedMeanings.toShow?.senseId : undefined);
  function onSenseShown(sense?: Element) {
    addedMeanings.toShow = undefined;
    if (!sense || !platform.features.hasHardwareKeyboard) return;
    firstTruthy([...sense.querySelectorAll('[data-field-id]')], field => findFirstTabbable(field))?.focus({preventScroll: true});
  }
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
          {#if features.comments && !mergedInto}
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
          {#if !mergedInto}
            <EntryMenu {entry} />
          {/if}
        </div>
      </div>
      {#if mergedInto}
        <div class="mb-2 px-2">
          <MergedEntryAlert into={mergedInto.entry} unsaved={unsavedEdit} onundo={undoMerge} />
        </div>
      {:else if deleted && !checkingMerge}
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
                readonly={!features.write || deleted || undoingMergeOf.has(entry.id)}
                {senseIdToShow}
                onsenseshown={onSenseShown}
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
          <CommentDialog
            bind:open={() => showCommentDialog, (v) => showComments = v}
            subjectType={SubjectType.Entry}
            subjectId={entry.id}
            unreadComments={entryUnreadResource.current}
            onUnreadCommentsChange={(comments) => entryUnreadResource.mutate(comments)}
            class={commentsDirection === 'vertical' ? 'rounded-none border-0 shadow-none' : undefined}
          />
        </ResizablePane>
      {/if}
    </ResizablePaneGroup>
  {:else if mergedInto && !entryResource.loading}
    <div class="flex items-start gap-2 p-2">
      {#if showClose && onClose}
        <XButton onclick={onClose} size="icon" />
      {/if}
      <MergedEntryAlert into={mergedInto.entry} onundo={undoMerge} />
    </div>
  {/if}
  {#if entryResource.loading && entryResource.current?.id !== entryId}
    <!-- Hidden for its first 300ms, so a fast load never flashes it; gone the moment the entry arrives -->
    <div class="absolute inset-0 opacity-50 bg-background z-10 animate-in fade-in delay-300 fill-mode-both">
      <Icon icon="i-mdi-loading" class="absolute inset-0 animate-spin m-auto size-12"></Icon>
    </div>
  {/if}
</div>
