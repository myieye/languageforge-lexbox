<script lang="ts">
  import {onDestroy, tick} from 'svelte';
  import {Icon} from '$lib/components/ui/icon';
  import EntryEditor from '$lib/entry-editor/object-editors/EntryEditor.svelte';
  import {resource, useEventListener, watch} from 'runed';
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
  import {dismissNotSaved, useEntryAutosave, useNotifyNotSaved} from '$lib/entry-editor/entry-autosave.svelte';
  import {copy} from '$lib/entry-editor/copy';
  import {changedTexts, keepStart, mergeEdit, mergeEdits, same, undoEdits, type Edit} from '$lib/entry-editor/merge-edit';
  import {AppNotification} from '$lib/notifications/notifications';
  import {createEntryOptions} from '$lib/create-entry-options';
  import {ConnectionLostError, onConnectionRestored, unlessConnectionLost} from '$lib/services/backend-connection';
  import {useProjectEventBus} from '$lib/services/event-bus';
  import {usePlatformFeaturesService} from '$lib/services/platform-features-service';
  import {useIdleService} from '$lib/services/idle-service.svelte';
  import {keepFocus} from '$lib/utils/keep-focus';
  import {findFirstTabbable} from '$lib/utils/tabbable';
  import {focusArea} from '$lib/utils/focus-area';
  import {useDialogsService} from '$lib/services/dialogs-service';
  import {useFeatures} from '$lib/services/feature-service';
  import type {ReadonlyDeep} from 'type-fest';
  import DictionaryEntry from '$lib/components/dictionary/DictionaryEntry.svelte';
  import HomographNumber from '$lib/components/dictionary/HomographNumber.svelte';
  import * as Alert from '$lib/components/ui/alert';
  import {pt} from '$lib/views/view-text';
  import {useViewService} from '$lib/views/view-service.svelte';
  import MergedEntryAlert from '$lib/merge/MergedEntryAlert.svelte';
  import {useMergedInto, useMergeUndo} from '$lib/merge/merge-undo.svelte';
  import {useAddedMeanings} from '$lib/entry-editor/added-meanings.svelte';
  import {useProjectStorage} from '$lib/storage/project-storage.svelte';
  import CommentDialog from '$lib/entry-editor/comments/CommentDialog.svelte';
  import {SubjectType} from '$lib/dotnet-types/generated-types/MiniLcm/Models/SubjectType';
  import type {IUserComment} from '$lib/dotnet-types/generated-types/MiniLcm/Models/IUserComment';
  import {ResizableHandle, ResizablePane, ResizablePaneGroup} from '$lib/components/ui/resizable';
  import {IsExtraLarge} from '$lib/hooks/is-extra-large.svelte';
  import VariantOfLine from '$lib/entry-editor/VariantOfLine.svelte';
  import ReadonlyChip from './ReadonlyChip.svelte';

  type DictionaryPreviewMode = 'show' | 'hide' | 'sticky';

  const writingSystemService = useWritingSystemService();
  const eventBus = useProjectEventBus();
  const miniLcmApi = useMiniLcmApi();
  const features = useFeatures();
  const platform = usePlatformFeaturesService();
  const dialogsService = useDialogsService();
  const viewService = useViewService();
  const mergeUndo = useMergeUndo();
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
  /** The entry as last put on screen. */
  let shownSnapshot = $state<ReadonlyDeep<IEntry>>();
  /** What the screen shows of an entry apart from the next edit: an edit is what differs from it. */
  const bases = new WeakMap<IEntry, ReadonlyDeep<IEntry>>();
  // An effect, so that a refreshed entry has none until it is on screen, with what is being typed in it
  watch(() => entry, (entry, previous) => {
    if (!entry || !shownSnapshot || bases.has(entry)) return;
    const before = previous?.id === entry.id ? startOf(previous) : undefined;
    bases.set(entry, before ? keepStart<ReadonlyDeep<IEntry>>(before, $state.snapshot(entry), shownSnapshot) : shownSnapshot);
  });

  /** What typing in an entry started from. A refused text was never there, so not that. */
  function startOf(edited: IEntry): ReadonlyDeep<IEntry> | undefined {
    const base = bases.get(edited);
    return base && undoEdits(refused.get(edited) ?? [], base);
  }

  const notifyNotSaved = useNotifyNotSaved();
  const autosave = useEntryAutosave();
  autosave.onSettled((id) => {
    if (id === entryId) void refresh();
  });
  /** What the backend refused, and the user was told about, but an entry on screen still has. */
  const refused = new WeakMap<IEntry, Edit<ReadonlyDeep<IEntry>>[]>();
  autosave.onRefused((edit) => {
    if (entry?.id === edit.after.id) refused.set(entry, [...refused.get(entry) ?? [], edit]);
  });

  function save(edited: IEntry) {
    const base = bases.get(edited);
    if (!base) {
      if (edited !== entry) throw new Error('Not sure what to compare against');
      // A field that a refresh removes saves its text in the entry from before it, but sometimes in the refreshed one too
      return;
    }
    const after = $state.snapshot(edited);
    const before = keepStart<ReadonlyDeep<IEntry>>(startOf(edited)!, after, base);
    bases.set(edited, after);
    if (same(before, after)) {
      // The typing was taken back, but the field kept a change from elsewhere away
      if (edited === entry && !same(after, shownSnapshot)) void refresh();
    } else if (deleted && merged.state !== 'deleted') unsent = [...unsent, {before, after}];
    else autosave.save(before, after);
  }

  /** Typed when the entry was gone. In a merged one it waits for "Undo merge"; for a deleted one, autosave says that it isn't saved. */
  let unsent = $state.raw<Edit<ReadonlyDeep<IEntry>>[]>([]);
  const unsentTexts = $derived(unsent.length ? changedTexts(unsent[0].before, mergeEdits(unsent, unsent[0].before).merged) : undefined);
  function sendUnsent(isBack = false) {
    // undoMerge brings them back itself. While it does, the word isn't merged any more, but not on screen again either
    if (bringingBack.has(entryId) || (merged.state === 'merged' && !isBack)) return;
    const edits = unsent;
    unsent = [];
    edits.forEach((edit) => sendOrName(edit, isBack));
  }
  function sendOrName({before, after}: Edit<ReadonlyDeep<IEntry>>, isBack = false) {
    if (bringingBack.has(after.id)) return; // with what was typed
    // An edit would be refused as one to a deleted entry
    if (after.id === mergedId && !isBack) return void notifyNotSaved(after, changedTexts(before, after));
    autosave.save(before, after);
  }
  // A closing page can't wait until it is known whether the entry was merged
  useIdleService().onLeaving(() => sendUnsent());
  // Its message about the merged word goes with it
  useEventListener(() => window, 'pagehide', () => {
    if (!bringingBack.has(entryId)) unsent.forEach((edit) => autosave.leaveToNextPage(edit));
  });
  /** Kept when the entry is left: nothing derived says any more then that it was merged */
  let mergedId: string | undefined;
  onDestroy(() => {
    const isBroughtBack = bringingBack.size > 0; // with what was typed
    // Later, because the fields save when they are removed
    void tick().then(() => {
      if (!isBroughtBack) unsent.forEach((edit) => sendOrName(edit));
    });
  });

  const entryResource = resource(
    () => dedupedEntryId,
    async (id, _previousId, {signal}) => {
      await editor?.commit();
      sendUnsent();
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
      const withUnsaved = autosave.withUnsaved(id, loaded);
      const entry = snapshotEntry(withUnsaved && copy(withUnsaved));
      if (thisLoad <= lastLoadBeforeDeletion) deleted = true;
      return entry;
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
    unsent = [];
    if (entry) mergedId = undefined;
    return entry;
  }

  // For entry updates that arrive OUTSIDE the resource fetcher (event bus), we must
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

  // Moving a field in the page would end a composition (e.g. Korean) in it
  let composingIn: EventTarget | null = null;
  let refreshAfterComposition = false;
  function onCompositionEnd() {
    composingIn = null;
    if (refreshAfterComposition) void refresh();
  }

  let lastLoad = 0;
  /** What was loading when the entry was deleted elsewhere can still bring it as it was before. */
  let lastLoadBeforeDeletion = 0;
  async function refresh() {
    const id = entryId;
    if (bringingBack.get(id) === 'saving') return; // refreshes afterwards
    const thisLoad = ++lastLoad;
    const refreshed = await miniLcmApi.getEntry(id);
    // entryId may have changed mid-fetch. With an unsaved edit, this runs again once that is settled.
    if (id !== entryId || bringingBack.get(id) === 'saving' || thisLoad !== lastLoad) return;
    if (!refreshed && entry?.id === id) deleted = true; // merged elsewhere, which can arrive as an edit
    const isOutdated = thisLoad <= lastLoadBeforeDeletion;
    if (isOutdated && unsent.length) return; // setEntry forgets them
    if (refreshed && !isOutdated) sendUnsent(true); // someone else undid the merge
    if (!refreshed || autosave.hasUnsaved(id)) return;
    // A field that was removed never says that its composition ended
    refreshAfterComposition = !!composingIn && composingIn === document.activeElement;
    if (refreshAfterComposition) return;
    const [shown, edited] = [shownSnapshot, entry];
    keepFocus(() => {
      setEntry(refreshed);
      if (isOutdated) deleted = true;
    });
    if (shown?.id !== id || edited?.id !== id) return; // was still switching to another entry
    // Only now, because a removed first translation joins its example on blur
    // With what was refused, so that text typed in e.g. a sense that couldn't be added counts as typed in a removed one
    const {merged: known} = mergeEdits(refused.get(edited) ?? [], shown);
    const {conflicts} = mergeEdit<ReadonlyDeep<IEntry> | undefined>(known, edited, shownSnapshot);
    const deletedTexts = conflicts.flatMap(c => c.deleted ? c.texts : []);
    if (deletedTexts.length) notifyNotSaved(refreshed, deletedTexts);
  }

  eventBus.onEntryDeleted(id => {
    if (id === entryId) {
      deleted = true;
      lastLoadBeforeDeletion = lastLoad;
    }
  });

  let deleted = $state(false);
  // Also for a word that was merged before it was opened, e.g. through a link
  const missingId = $derived(deleted || (!entryResource.loading && !entryResource.current) ? dedupedEntryId : undefined);
  const merged = useMergedInto(() => missingId);
  watch(() => merged.state, (state) => {
    if (state === 'merged') mergedId = entryId;
    else if (state || mergedId === entryId) mergedId = undefined;
    if (state === 'deleted') sendUnsent();
    // The page mentions what was typed. In a deleted one, that comes when the user leaves the field.
    else if (state === 'merged') void editor?.commit();
  });

  /** The word is back before all of its text is. Typed in then, that text would be replaced. */
  const bringingBack = new SvelteMap<string, 'saving' | 'loading'>();
  async function undoMerge() {
    const id = entryId;
    // What was typed goes with what it was typed on
    const before = entry && undoEdits(unsent, startOf(entry)!) as IEntry;
    const onScreen = entry && $state.snapshot(entry);
    bringingBack.set(id, 'saving');
    try {
      await unlessConnectionLost(async () => {
        await mergeUndo.undo(id);
        let restored = await miniLcmApi.getEntry(id);
        // also what was on its way when the entry was merged, and refused then
        if (restored && before && onScreen && !same(before, onScreen)) restored = await miniLcmApi.updateEntry(before, onScreen);
        if (restored) dismissNotSaved(restored);
        bringingBack.set(id, 'loading');
        if (id !== entryId) return;
        unsent = []; // they were brought back too
        await refresh();
      });
    } catch (error) {
      if (error instanceof ConnectionLostError) return; // the app shows that, and refreshes afterwards
      // The word can be back without what was typed. Then that is saved like any other edit, which also says so if it fails again
      bringingBack.delete(id);
      if (id === entryId) void refresh();
      throw error;
    } finally {
      bringingBack.delete(id);
    }
  }

  async function restore() {
    if (!entry) return;
    const {id} = entry;
    await miniLcmApi.createEntry(entry, createEntryOptions.asIs);
    // Not the answer: the entry was on screen as soon as it was back, so it can have been edited or left meanwhile
    if (id === entryId) await refresh();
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

  // A comment on a merged word would go to the other one without a word about it
  const showCommentDialog = $derived(showComments && features.comments && merged.state !== 'merged');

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
    if (dialogsService.addedEntryId === loadedEntryId) return focusArea(editorRef, headwordTitle);
    if (loadedEntryId === entryId) dialogsService.addedEntryId = undefined;
    if (platform.features.hasHardwareKeyboard) findFirstTabbable(editorRef)?.focus();
  });
  onDestroy(() => dialogsService.addedEntryId = undefined);

  const senseIdToShow = $derived(addedMeanings.toShow?.entryId === entry?.id ? addedMeanings.toShow?.senseId : undefined);
  function onSenseShown(sense?: Element) {
    addedMeanings.toShow = undefined;
    const field = [...sense?.querySelectorAll<HTMLElement>('[data-field-id]') ?? []].find(field => findFirstTabbable(field));
    focusArea(field ?? editorRef, field?.querySelector('[id]')?.textContent ?? headwordTitle);
  }
</script>

<svelte:document oncompositionstart={(e) => composingIn = e.target} oncompositionend={onCompositionEnd} />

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
      <div class={cn('max-md:p-2 flex justify-between', !entry.variantOf.length && 'md:mb-4')}>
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
          {#if features.comments && merged.state !== 'merged'}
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
          {#if merged.state !== 'merged'}
            <EntryMenu {entry} />
          {/if}
        </div>
      </div>
      <VariantOfLine {entry} class="px-4 pb-2 max-md:text-center md:mb-2" />
      {#if merged.state === 'merged'}
        <div class="mb-2 px-2">
          <MergedEntryAlert mergedId={entryId} into={merged.entry} unsaved={unsentTexts} onundo={undoMerge} />
        </div>
      {:else if deleted && merged.state}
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
                readonly={!features.write || deleted || bringingBack.has(entry.id)}
                {senseIdToShow}
                onsenseshown={onSenseShown}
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
  {:else if merged.state === 'merged'}
    <div class="flex items-start gap-2 p-2">
      {#if showClose && onClose}
        <XButton onclick={onClose} size="icon" />
      {/if}
      <MergedEntryAlert mergedId={entryId} into={merged.entry} onundo={undoMerge} />
    </div>
  {/if}
  {#if entryResource.loading && entryResource.current?.id !== entryId}
    <!-- Hidden for its first 300ms, so a fast load never flashes it; gone the moment the entry arrives -->
    <div class="absolute inset-0 opacity-50 bg-background z-10 animate-in fade-in delay-300 fill-mode-both">
      <Icon icon="i-mdi-loading" class="absolute inset-0 animate-spin m-auto size-12"></Icon>
    </div>
  {/if}
</div>
