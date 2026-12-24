<script lang="ts">
  import {onDestroy, tick} from 'svelte';
  import * as Alert from '$lib/components/ui/alert';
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
  import {useEntryAutosave, useNotifyNotSaved} from '$lib/entry-editor/entry-autosave.svelte';
  import {copy} from '$lib/entry-editor/entry-persistence.svelte';
  import {mergeEdit} from '$lib/entry-editor/merge-edit';
  import {AppNotification} from '$lib/notifications/notifications';
  import {createEntryOptions} from '$lib/create-entry-options';
  import {onConnectionRestored} from '$lib/services/backend-connection';
  import {useProjectEventBus} from '$lib/services/event-bus';
  import {usePlatformFeaturesService} from '$lib/services/platform-features-service';
  import {findFirstTabbable} from '$lib/utils/tabbable';
  import {useFeatures} from '$lib/services/feature-service';
  import type {ReadonlyDeep} from 'type-fest';
  import DictionaryEntry from '$lib/components/dictionary/DictionaryEntry.svelte';
  import HomographNumber from '$lib/components/dictionary/HomographNumber.svelte';
  import {useViewService} from '$lib/views/view-service.svelte';
  import {pt} from '$lib/views/view-text';
  import {useProjectStorage} from '$lib/storage/project-storage.svelte';
  import CommentDialog from '$lib/entry-editor/comments/CommentDialog.svelte';
  import {SubjectType} from '$lib/dotnet-types/generated-types/MiniLcm/Models/SubjectType';
  import type {IUserComment} from '$lib/dotnet-types/generated-types/MiniLcm/Models/IUserComment';
  import {ResizableHandle, ResizablePane, ResizablePaneGroup} from '$lib/components/ui/resizable';
  import {IsExtraLarge} from '$lib/hooks/is-extra-large.svelte';
  import ReadonlyChip from './ReadonlyChip.svelte';
  import DeletedEntryAlert from '$lib/restore/DeletedEntryAlert.svelte';
  import {useRestoreEntry} from '$lib/restore/use-restore-entry';
  import {useHistoryService} from '$lib/services/history-service';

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
  }: {
    entryId: string;
    onClose?: () => void;
    showClose?: boolean;
    showComments?: boolean;
    /** Previous and next in the word list. Left out when there is no list to step through. */
    step?: {to: (direction: 1 | -1) => void, can: (direction: 1 | -1) => boolean};
  } = $props();

  // Reactive firewall:
  // When we delete the current entry, the resource gets retriggered with the same/deleted entryId
  // (due to parent updates/reactivity) and then getEntry returns undefined, so we lose the entry.
  // We want to keep the deleted entry in the view, so the user can optionally restore it.
  const dedupedEntryId = $derived(entryId);

  let editor = $state<EntryEditor>();
  /** The entry as last put on screen. */
  let shownSnapshot = $state<ReadonlyDeep<IEntry>>();
  /** What the screen shows of an entry apart from the next edit: an edit is what differs from it. */
  const bases = new WeakMap<IEntry, ReadonlyDeep<IEntry>>();
  // An effect, so that a refreshed entry has none until it is on screen
  watch(() => entry, (entry) => {
    if (entry && shownSnapshot && !bases.has(entry)) bases.set(entry, shownSnapshot);
  });

  const notifyNotSaved = useNotifyNotSaved();
  const autosave = useEntryAutosave();
  autosave.onSettled((id) => {
    if (id === entryId) void refresh();
  });

  function save(edited: IEntry) {
    const before = bases.get(edited);
    if (!before) {
      if (edited !== entry) throw new Error('Not sure what to compare against');
      // A field that a refresh removes saves its text in the entry from before it, but sometimes in the refreshed one too
      return;
    }
    const after = $state.snapshot(edited);
    bases.set(edited, after);
    autosave.save(before, after);
  }

  const entryResource = resource(
    () => dedupedEntryId,
    async (id, _previousId, {signal}) => {
      await editor?.commit();
      let loaded: IEntry | undefined;
      let thisLoad: number;
      do {
        thisLoad = ++lastLoad;
        loaded = await miniLcmApi.getEntry(id);
        // resource() would show the answer that came last, even if another entry was opened meanwhile
        signal.throwIfAborted();
      } while (thisLoad !== lastLoad); // a refresh was started meanwhile, so this may be out of date
      // The fetcher's return value is what sets entryResource.current, so we must NOT also
      // call entryResource.mutate() here or current gets set twice and reactivity double-fires.
      const entry = autosave.withUnsaved(id, loaded);
      return snapshotEntry(entry && copy(entry));
    },
  );

  onDestroy(() => {
    const [id, title] = [entryId, headwordTitle];
    // Later, because the fields save when they are removed
    void tick().then(() => {
      if (!autosave.interrupted || !autosave.hasUnsaved(id)) return;
      AppNotification.display($t`Your last changes to "${title}" are not saved yet. They will be saved when the connection is back.`, {type: 'warning', timeout: 'long'});
    });
  });

  function snapshotEntry(entry: IEntry | undefined): IEntry | undefined {
    // IMMEDIATELY take a snapshot to ensure it doesn't get mutated by the editor before EntryPersistence gets it.
    // (dirty fields immediately push their current dirty value into the entry object, which can corrupt the update diff.)
    shownSnapshot = entry ? Object.freeze(copy(entry)) : undefined;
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
    if (id === entryId) void refresh();
  });
  // changes from elsewhere were missed meanwhile
  onConnectionRestored(() => void refresh());

  let lastLoad = 0;
  async function refresh() {
    const id = entryId;
    const thisLoad = ++lastLoad;
    const refreshed = await miniLcmApi.getEntry(id);
    // entryId may have changed mid-fetch. With an unsaved edit, this runs again once that is settled.
    if (id !== entryId || thisLoad !== lastLoad || !refreshed || autosave.hasUnsaved(id)) return;
    if (shownSnapshot?.id === id && entry?.id === id) { // not while still switching to another entry
      const {conflicts} = mergeEdit<ReadonlyDeep<IEntry>>(shownSnapshot, entry, refreshed);
      const deletedTexts = conflicts.flatMap(c => c.deleted ? c.texts : []);
      if (deletedTexts.length) notifyNotSaved(refreshed, deletedTexts);
    }
    setEntry(refreshed);
  }

  eventBus.onEntryDeleted(id => {
    if (id === entryId) {
      deleted = true;
    }
  });

  const historyService = useHistoryService();
  const restoreEntry = useRestoreEntry();
  // Also for an entry that was deleted before it was opened, e.g. through a link
  const deletedEntry = resource(
    () => deleted || (!entryResource.loading && !entryResource.current) ? dedupedEntryId : undefined,
    async (id) => id ? historyService.getDeletedEntry(id) : undefined,
  );

  async function restore() {
    const id = entryId;
    const before = shownSnapshot as IEntry | undefined;
    const onScreen = entry && $state.snapshot(entry);
    let restored: IEntry;
    if (historyService.loaded) {
      restored = await restoreEntry(id);
      // text that was typed when the entry was deleted elsewhere, so it was never saved
      if (before && onScreen) restored = await miniLcmApi.updateEntry(before, onScreen);
    } else if (onScreen) {
      restored = await miniLcmApi.createEntry(onScreen, createEntryOptions.asIs);
    } else return;
    if (id === entryId) setEntry(restored);
  }

  let entry = $derived(entryResource.current ?? undefined);
  const bestHeadword = $derived(entry ? writingSystemService.viewBestHeadword(entry, viewService.currentView) : '');
  // Plain text for the title tooltip; the heading itself renders the homograph number as a <sub>
  const headwordTitle = $derived((entry && writingSystemService.viewBestHeadwordWithHomograph(entry, viewService.currentView)) || $t`Untitled`);
  // An edit typed into the outgoing entry after its commit can't be saved once the next entry arrives
  const switchingEntry = $derived(entry?.id !== entryId && !entryResource.error);
  const dictionaryPreview: DictionaryPreviewMode = $derived(
    isDictionaryPreviewMode(dictionaryPreviewStorage.current) ? dictionaryPreviewStorage.current : 'show'
  );
  function isDictionaryPreviewMode(value: string): value is DictionaryPreviewMode {
    return value === 'show' || value === 'hide' || value === 'sticky';
  }
  const sticky = $derived(dictionaryPreview === 'sticky');

  let deleted = $state(false);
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
    if (platform.features.hasHardwareKeyboard && !stepButtons?.contains(document.activeElement)) findFirstTabbable(editorRef)?.focus();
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
            <div class="contents" bind:this={stepButtons}>
              <Button variant="ghost" size="icon" icon="i-mdi-chevron-up" title={previous} aria-label={previous} aria-keyshortcuts="Alt+PageUp"
                aria-disabled={!step.can(-1)} class="aria-disabled:opacity-50" onclick={() => step.to(-1)} />
              <Button variant="ghost" size="icon" icon="i-mdi-chevron-down" title={next} aria-label={next} aria-keyshortcuts="Alt+PageDown"
                aria-disabled={!step.can(1)} class="aria-disabled:opacity-50" onclick={() => step.to(1)} />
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
          <EntryMenu {entry} />
        </div>
      </div>
      {#if deleted}
        <div class="mb-2 px-2">
          <DeletedEntryAlert deletionSynced={deletedEntry.current?.deletionSynced} {restore} />
        </div>
      {/if}
      {#if autosave.interrupted}
        <div class="mb-2 px-2">
          <Alert.Root variant="destructive">
            <Icon icon="i-mdi-alert-circle" />
            <Alert.Description>
              {$t`Not saved yet: your last changes will be saved when the connection is back.`}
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
                readonly={!features.write || deleted}
                onchange={(changed) => save(changed.entry)}
                ondelete={(deleted) => save(deleted.entry)} />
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
  {:else if !entryResource.loading && !deletedEntry.loading}
    <header class="p-2 md:p-0">
      <div class="mb-2 md:mb-4 flex">
        {#if showClose && onClose}
          <XButton onclick={onClose} size="icon" />
        {/if}
        {#if deletedEntry.current}
          <h2 class="ml-4 text-2xl font-semibold min-w-0 flex-1 truncate">
            {writingSystemService.viewBestHeadwordWithHomograph(deletedEntry.current.entry, viewService.currentView) || $t`Untitled`}
          </h2>
        {/if}
      </div>
      {#if deletedEntry.current}
        <DeletedEntryAlert deletionSynced={deletedEntry.current.deletionSynced} {restore} />
      {/if}
    </header>
    {#if !deletedEntry.current && !entryResource.error && !deletedEntry.error}
      <!-- e.g. a link to a word that hasn't reached this device yet -->
      <p class="grow grid place-items-center text-center text-muted-foreground">
        {pt($t`Entry not found`, $t`Word not found`, viewService.currentView)}
      </p>
    {/if}
  {/if}
  {#if entryResource.loading && entryResource.current?.id !== entryId}
    <!-- Hidden for its first 300ms, so a fast load never flashes it; gone the moment the entry arrives -->
    <div class="absolute inset-0 opacity-50 bg-background z-10 animate-in fade-in delay-300 fill-mode-both">
      <Icon icon="i-mdi-loading" class="absolute inset-0 animate-spin m-auto size-12"></Icon>
    </div>
  {/if}
</div>
