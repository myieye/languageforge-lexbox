<script lang="ts">
  import {onDestroy, tick} from 'svelte';
  import {initSaveOwnPart} from '$lib/entry-editor/own-part-saves';
  import {Icon} from '$lib/components/ui/icon';
  import EntryEditor from '$lib/entry-editor/object-editors/EntryEditor.svelte';
  import {resource, useEventListener, watch} from 'runed';
  import {SvelteMap} from 'svelte/reactivity';
  import {useMiniLcmApi} from '$lib/services/service-provider';
  import SpecialLetterRow from '$lib/special-letters/SpecialLetterRow.svelte';
  import ViewPicker from './EditorViewOptions.svelte';
  import EntryMenu from './EntryMenu.svelte';
  import {unwrittenName} from '$lib/components/dictionary/unwritten-word';
  import NotificationRoom from '$lib/notifications/NotificationRoom.svelte';
  import {ScrollArea} from '$lib/components/ui/scroll-area';
  import {cn} from '$lib/utils';
  import {useWritingSystemService} from '$project/data';
  import {t} from 'svelte-i18n-lingui';
  import {Toggle} from '$lib/components/ui/toggle';
  import {Button, XButton} from '$lib/components/ui/button';
  import {ReviewState, type IEntry, type IExampleSentence, type ISense} from '$lib/dotnet-types';
  import {dismissNotSaved, useEntryAutosave, useNotifyNotSaved, useSaveOverNewer, useWarnIfUnsaved} from '$lib/entry-editor/entry-autosave.svelte';
  import UnsavedAlert from '$lib/entry-editor/UnsavedAlert.svelte';
  import {copy} from '$lib/entry-editor/copy';
  import {changedTexts, keepStart, mergeEdit, mergeEdits, same, undoEdits, type Edit} from '$lib/entry-editor/merge-edit';
  import {ConnectionLostError, onConnectionRestored, unlessConnectionLost} from '$lib/services/backend-connection';
  import {useProjectEventBus} from '$lib/services/event-bus';
  import {usePlatformFeaturesService} from '$lib/services/platform-features-service';
  import {useIdleService} from '$lib/services/idle-service.svelte';
  import {keepFocus} from '$lib/utils/keep-focus';
  import {findFirstTabbable} from '$lib/utils/tabbable';
  import {useDialogsService} from '$lib/services/dialogs-service';
  import {focusArea} from '$lib/utils/focus-area';
  import {findField, focusedField, type FieldPlace} from '$lib/utils/field-place';
  import {useFeatures} from '$lib/services/feature-service';
  import type {ReadonlyDeep} from 'type-fest';
  import DictionaryEntry from '$lib/components/dictionary/DictionaryEntry.svelte';
  import LimitedHeight from '$lib/components/limited-height.svelte';
  import HomographNumber from '$lib/components/dictionary/HomographNumber.svelte';
  import {formatNumber} from '$lib/components/ui/format';
  import {useViewService} from '$lib/views/view-service.svelte';
  import {pt} from '$lib/views/view-text';
  import {useAddedMeanings} from '$lib/entry-editor/added-meanings.svelte';
  import {useProjectStorage} from '$lib/storage/project-storage.svelte';
  import CommentDialog from '$lib/entry-editor/comments/CommentDialog.svelte';
  import {SubjectType} from '$lib/dotnet-types/generated-types/MiniLcm/Models/SubjectType';
  import {EntryCommentSummary} from '$lib/entry-editor/comments/entry-comment-summary.svelte';
  import {canStartAbout} from '$lib/entry-editor/comments/comment-subjects';
  import type {SubjectComments} from '$lib/entry-editor/comments/SubjectCommentsButton.svelte';
  import {ResizableHandle, ResizablePane, ResizablePaneGroup} from '$lib/components/ui/resizable';
  import {IsExtraLarge} from '$lib/hooks/is-extra-large.svelte';
  import VariantOfLine from '$lib/entry-editor/VariantOfLine.svelte';
  import ReadonlyChip from './ReadonlyChip.svelte';
  import {directionFor} from '$lib/writing-system/text-direction';
  import DeletedEntryAlert from '$lib/restore/DeletedEntryAlert.svelte';
  import MergedEntryAlert from '$lib/merge/MergedEntryAlert.svelte';
  import {useMergedInto, useMergeUndo} from '$lib/merge/merge-undo.svelte';
  import {useDeletedPartNotice} from '$lib/restore/deleted-notice';
  import {useRestoreEntry} from '$lib/restore/use-restore-entry';
  import {useHistoryService} from '$lib/services/history-service';
  import ReviewBar, {type LastMarked} from '$project/review/ReviewBar.svelte';
  import {OpenWordReview, type Loaded} from '$project/review/open-word-review.svelte';
  import {useReviewsInUse} from '$project/review/reviews-in-use.svelte';
  import NoAccessChip from '$project/sync/NoAccessChip.svelte';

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
    senseId = undefined,
    onClose,
    showClose = false,
    showComments = $bindable(false),
    step = undefined,
    reviewing = undefined,
  }: {
    entryId: string;
    /** The sense to bring into view. */
    senseId?: string;
    onClose?: () => void;
    showClose?: boolean;
    showComments?: boolean;
    /** Previous and next in the word list. Left out when there is no list to step through. */
    step?: {
      to: (direction: 1 | -1) => void,
      can: (direction: 1 | -1) => boolean,
      place: () => {number: number, count: number} | undefined,
      /** Whether that word was opened this way, and not picked in the list or just added */
      reached: (entryId: string) => boolean,
    };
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
  const saveOverNewer = useSaveOverNewer();
  autosave.onSettled((id) => {
    saving.get(id)?.forEach(({resolve}) => resolve());
    saving.delete(id);
    if (id === entryId) void refresh();
  });
  /** What the backend refused, and the user was told about, but an entry on screen still has. */
  const refused = new WeakMap<IEntry, Edit<ReadonlyDeep<IEntry>>[]>();
  autosave.onRefused((edit) => {
    saving.get(edit.after.id)?.forEach(({reject}) => reject(new Error('An edit was refused')));
    saving.delete(edit.after.id);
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
    else {
      autosave.save(before, after);
      keepOpenWordSaving(after);
    }
  }

  /** A mark waits until everything typed is stored, and isn't set when some of it was refused */
  function keepOpenWordSaving(after: ReadonlyDeep<IEntry>) {
    if (!autosave.hasUnsaved(after.id)) return;
    void openWord.saving(after, () => untilSaved(after.id)).catch(() => undefined); // the user was told already
  }
  function untilSaved(id: string): Promise<void> {
    return new Promise((resolve, reject) => saving.set(id, [...saving.get(id) ?? [], {resolve, reject}]));
  }

  const showDeletedPartNotice = useDeletedPartNotice();
  function savePartDeletion(deleted: {entry: IEntry, sense?: ISense, example?: IExampleSentence}) {
    save(deleted.entry);
    // Nothing can be restored before the backend knows of the deletion
    if (autosave.hasUnsaved(deleted.entry.id)) void untilSaved(deleted.entry.id).then(() => showDeletedPartNotice(deleted), () => undefined);
  }
  // eslint-disable-next-line svelte/prefer-svelte-reactivity -- never read for rendering
  const saving = new Map<string, {resolve: () => void, reject: (error: Error) => void}[]>();

  /** Typed when the entry was gone. In a merged one it waits for "Undo merge"; for a deleted one, autosave says that it isn't saved. */
  let unsent = $state.raw<Edit<ReadonlyDeep<IEntry>>[]>([]);
  const unsentTexts = $derived(unsent.length ? changedTexts(unsent[0].before, mergeEdits(unsent, unsent[0].before).merged) : undefined);
  function sendUnsent(isBack = false) {
    // bringBack does it itself. Meanwhile the entry isn't merged any more, but not on screen again either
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
    keepOpenWordSaving(after);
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
      let loaded: Loaded;
      let thisLoad: number;
      do {
        thisLoad = ++lastLoad;
        loaded = await openWord.load(id);
        // resource() would show the answer that came last, even if another entry was opened meanwhile
        signal.throwIfAborted();
      } while (thisLoad !== lastLoad); // a refresh was started meanwhile, so this may be out of date
      // The fetcher's return value is what sets entryResource.current, so we must NOT also
      // call entryResource.mutate() here or current gets set twice and reactivity double-fires.
      openWord.show(loaded);
      const withUnsaved = autosave.withUnsaved(id, loaded.entry);
      if (withUnsaved && autosave.hasUnsaved(id)) keepOpenWordSaving(withUnsaved);
      const entry = snapshotEntry(withUnsaved && copy(withUnsaved));
      if (thisLoad <= lastLoadBeforeDeletion) deleted = true;
      return entry;
    },
  );

  const warnIfUnsaved = useWarnIfUnsaved();
  onDestroy(() => {
    const left = entry && $state.snapshot(entry);
    // Later, because the fields save when they are removed
    if (left) void tick().then(() => warnIfUnsaved(left));
  });

  function snapshotEntry(entry: IEntry | undefined): IEntry | undefined {
    // IMMEDIATELY take a snapshot to ensure it doesn't get mutated by the editor before it is compared.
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
    const loaded = await openWord.load(id);
    if (thisLoad !== lastLoad) return;
    putOnScreen(id, loaded, thisLoad <= lastLoadBeforeDeletion);
  }

  function putOnScreen(id: string, loaded: Loaded, isOutdated = false) {
    const refreshed = loaded.entry;
    // entryId may have changed mid-fetch. With an unsaved edit, this runs again once that is settled.
    if (id !== entryId || bringingBack.get(id) === 'saving') return;
    if (!refreshed && entry?.id === id) deleted = true; // merged elsewhere, which can arrive as an edit
    if (isOutdated && unsent.length) return; // setEntry forgets them
    if (refreshed && !isOutdated) sendUnsent(true); // someone else undid the merge
    if (!refreshed || autosave.hasUnsaved(id)) return;
    // A field that was removed never says that its composition ended
    refreshAfterComposition = !!composingIn && composingIn === document.activeElement;
    if (refreshAfterComposition || !openWord.show(loaded)) return;
    const [shown, edited] = [shownSnapshot, entry];
    keepFocus(() => {
      setEntry(refreshed);
      if (isOutdated) deleted = true;
    });
    if (shown?.id !== id || edited?.id !== id) return; // was still switching to another entry
    // Only what isn't sent yet: autosave reports the rest. Only now, because a removed first translation joins its example on blur
    const {conflicts} = mergeEdit<ReadonlyDeep<IEntry> | undefined>(bases.get(edited) ?? shown, edited, shownSnapshot);
    const deletedTexts = conflicts.flatMap(c => c.deleted ? c.texts : []);
    if (deletedTexts.length) notifyNotSaved(refreshed, deletedTexts, 'part');
  }

  eventBus.onEntryDeleted(id => {
    if (id !== entryId) return;
    deleted = true;
    lastLoadBeforeDeletion = lastLoad;
  });

  let deleted = $state(false);
  const historyService = useHistoryService();
  const restoreEntry = useRestoreEntry();
  // Also for an entry that was deleted before it was opened, e.g. through a link
  const deletedId = $derived(deleted || (!entryResource.loading && !entryResource.current) ? dedupedEntryId : undefined);
  const deletedEntry = resource(
    () => deletedId,
    async (id) => id ? historyService.getDeletedEntry(id) : undefined,
  );
  const merged = useMergedInto(() => deletedId);
  watch(() => merged.state, (state) => {
    if (state === 'merged') mergedId = entryId;
    else if (state || mergedId === entryId) mergedId = undefined;
    if (state === 'deleted') sendUnsent();
    // The page mentions what was typed. In a deleted one, that comes when the user leaves the field.
    else if (state === 'merged') void editor?.commit();
  });
  // A sync may have sent the deletion. Not refetch(): its loading state would take the Restore button off the screen.
  eventBus.onSync(() => {
    const id = deletedId;
    if (!id) return;
    void historyService.getDeletedEntry(id).then(found => {
      if (found && id === deletedId) deletedEntry.mutate(found);
    });
  });

  /** The entry is back before all of its text is. Typed in then, that text would be replaced. */
  const bringingBack = new SvelteMap<string, 'saving' | 'loading'>();
  async function bringBack(bring: (id: string, onScreen: IEntry | undefined) => Promise<void>) {
    const id = entryId;
    bringingBack.set(id, 'saving');
    try {
      await unlessConnectionLost(async () => {
        await bring(id, entry && $state.snapshot(entry));
        bringingBack.set(id, 'loading');
        if (id !== entryId) return;
        unsent = []; // they were brought back too
        await refresh();
      });
    } catch (error) {
      if (error instanceof ConnectionLostError) return; // the app shows that, and refreshes afterwards
      // The entry can be back without what was typed. Then that is saved like any other edit, which also says so if it fails again
      bringingBack.delete(id);
      if (id === entryId) void refresh();
      throw error;
    } finally {
      bringingBack.delete(id);
    }
  }

  function restore() {
    const before = shownSnapshot as IEntry | undefined;
    return bringBack(async (id, onScreen) => {
      let restored: IEntry;
      if (historyService.loaded) {
        restored = await restoreEntry(id);
        // text that was typed when the entry was deleted elsewhere, so it was never saved
        if (before && onScreen) restored = await saveOverNewer(before, onScreen);
      } else if (onScreen) {
        restored = await restoreEntry(id, onScreen);
      } else return;
      dismissNotSaved(restored); // typed text was refused while the entry was deleted
    });
  }

  function undoMerge() {
    // What was typed goes with what it was typed on
    const before = entry && undoEdits(unsent, startOf(entry)!) as IEntry;
    return bringBack(async (id, onScreen) => {
      await mergeUndo.undo(id);
      let restored = await miniLcmApi.getEntry(id);
      // also what was on its way when the entry was merged, and refused then
      if (restored && before && onScreen && !same(before, onScreen)) restored = await saveOverNewer(before, onScreen);
      if (restored) dismissNotSaved(restored);
    });
  }

  // The button that brought the word back goes with the alert
  watch(() => deleted, (_, before) => {
    // Others can bring it back too, while a new word is being typed in a dialog
    if (before && !deleted) void tick().then(() => { if (document.activeElement === document.body) focusArea(editorRef, headwordTitle); });
  }, {lazy: true});

  let entry = $derived(entryResource.current ?? undefined);
  const bestHeadword = $derived(entry && writingSystemService.viewBestHeadwordIn(entry, viewService.currentView));
  // Plain text for the title tooltip; the heading itself renders the homograph number as a <sub>
  const headwordTitle = $derived(entry
    ? writingSystemService.viewBestHeadwordWithHomograph(entry, viewService.currentView) || unwrittenName(entry, writingSystemService.vernacular)
    : $t`Untitled`);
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

  const canReview = $derived(!!features.reviews && !!features.write && !deleted);
  let reviewBar = $state<ReviewBar>();
  // The word can be on the screen before the project says that it has reviews, or before somebody's first mark
  watch(() => features.reviews && reviewsInUse.current && !!entry && !openWord.review, missing => {
    if (missing) void refresh();
  });

  let lastMarked = $state.raw<LastMarked>();
  async function reviewedAt(id: string): Promise<string | undefined> {
    return (await miniLcmApi.getEntryReviews([id]))[0]?.reviewedAt;
  }
  async function markReviewed() {
    const marked = {id: entryId, headword: bestHeadword?.value || headwordTitle};
    if (entry?.id !== marked.id) return;
    reviewsInUse.marked(); // before, so the bar can also say why a word wasn't marked
    if (!await openWord.mark(() => editor?.commit(), loaded => putOnScreen(marked.id, loaded))) return;
    lastMarked = {...marked, reviewedAt: await reviewedAt(marked.id)};
    if (entryId !== marked.id) return;
    await refresh();
    if (entryId === marked.id) reviewing?.next();
  }

  async function removeReviewMark(id: string, undo = false) {
    // Undo doesn't take away what somebody else marked since
    const isNewer = id === lastMarked?.id && await reviewedAt(id) !== lastMarked.reviewedAt;
    if (!isNewer || !undo) await miniLcmApi.removeReviewMark(id);
    if (lastMarked?.id === id) lastMarked = undefined;
    if (id === entryId) openWord.settle();
    if (id === entryId) await refresh();
    else reviewing?.open(id);
  }

  let commentsButton = $state<HTMLElement | null>(null);
  let commentsPanel = $state<HTMLElement>();
  /** The button of a meaning or example that opened the comments */
  let subjectCommentsButton: Element | null = null;
  /** With the focus: the panel comes after the whole word in the Tab order, and closing it removes the button that was pressed. */
  async function toggleComments(show: boolean): Promise<void> {
    const opener = !show && subjectCommentsButton instanceof HTMLElement ? subjectCommentsButton : undefined;
    subjectCommentsButton = null;
    showComments = show;
    await tick();
    (show ? commentsPanel?.querySelector('button') : opener?.isConnected ? opener : commentsButton)?.focus();
  }

  const commentSummary = new EntryCommentSummary(() => dedupedEntryId);
  const entryUnreadCount = $derived(commentSummary.unread.length);
  let requestedSubjectId = $state<string>();

  watch(
    () => showCommentDialog,
    (isOpen) => {
      if (isOpen && features.comments) void commentSummary.refetch();
      if (!isOpen) requestedSubjectId = undefined;
    },
  );

  const subjectComments: SubjectComments = {
    get canStart() { return !!features.commentWrite && canStartAbout(SubjectType.Sense); },
    of: (id) => commentSummary.of(id),
    show: (id) => {
      if (!showComments) subjectCommentsButton = document.activeElement;
      requestedSubjectId = id;
      showComments = true;
      // Below xl the comments take the space that it was in
      if (!IsExtraLarge.value) setTimeout(() => editor?.show(id));
    },
  };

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
  // Whoever goes through the words to fill in one field stays in that field
  let fieldToKeep: FieldPlace | undefined;
  watch.pre(() => entryId, (_id, previousId) => {
    const stepped = step?.reached(entryId);
    const field = stepped ? focusedField(editorRef) : undefined;
    // Stepping on before the last word has loaded: no field has the focus then
    if (!stepped || field || loadedEntryId === previousId) fieldToKeep = field;
  });
  watch([() => [loadedEntryId, senseId, entryScrollViewportRef, editorRef, platform.features.hasHardwareKeyboard]], () => {
    // the last entry is still shown; this runs again once the selected one is
    if (entry?.id !== entryId) return;
    const senseElement = senseId && entry.senses.length > 1 ? editor?.showSense(senseId) : undefined;
    if (!senseElement) entryScrollViewportRef?.scrollTo({ top: 0, left: 0 });
    if (dialogsService.addedEntryId === entry.id) return focusArea(editorRef, headwordTitle);
    dialogsService.addedEntryId = undefined;
    // Pressed again, a Next button without the focus would type into the word instead
    if (platform.features.hasHardwareKeyboard && !stepButtons?.contains(document.activeElement) && !reviewBar?.hasFocus()) {
      // by field, since a sense starts with buttons to move and delete it; the view can hide some fields
      const fields = senseElement ? [...senseElement.querySelectorAll<HTMLElement>('[data-field-id]')] : [editorRef];
      const kept = fieldToKeep && findField(senseElement ?? editorRef, fieldToKeep);
      (kept ?? fields.map(field => findFirstTabbable(field)).find(field => !!field))?.focus({preventScroll: !!senseElement});
    }
  });

  const senseIdToShow = $derived(addedMeanings.toShow?.entryId === entry?.id ? addedMeanings.toShow?.senseId : undefined);
  function onSenseShown(sense?: Element) {
    addedMeanings.toShow = undefined;
    const field = [...sense?.querySelectorAll<HTMLElement>('[data-field-id]') ?? []].find(field => findFirstTabbable(field));
    focusArea(field ?? editorRef, field?.querySelector('[id]')?.textContent ?? headwordTitle);
  }
  onDestroy(() => dialogsService.addedEntryId = undefined);
</script>

<svelte:document oncompositionstart={(e) => composingIn = e.target} oncompositionend={onCompositionEnd} />

{#snippet preview(entry: IEntry)}
  <div class="md:pb-3">
    <div class="rounded bg-muted/80 dark:bg-muted/50">
      {#key entry.id}
        <LimitedHeight limitClass="max-h-[30dvh] md:max-h-[50dvh]" expandedClass={cn(sticky && 'max-h-[60dvh] overflow-y-auto')}>
          <DictionaryEntry {entry} showLinks showSemanticDomains class="p-4">
            {#snippet actions()}
              <Toggle bind:pressed={() => sticky, (value) => void dictionaryPreviewStorage.set(value ? 'sticky' : 'show')}
                aria-label={$t`Toggle pinned`} class="aspect-square" size="sm">
                <Icon icon="i-mdi-pin-outline" class="size-5" />
              </Toggle>
            {/snippet}
          </DictionaryEntry>
        </LimitedHeight>
      {/key}
    </div>
  </div>
{/snippet}

<div class="h-full flex flex-col relative">
  {#if entry}
    <header>
      <div class={cn('max-md:p-2 flex flex-wrap justify-between', !entry.variantOf.length && 'md:mb-4')}>
        {#if showClose && onClose}
          <XButton onclick={onClose} size="icon" />
        {/if}
        <!-- flex-1 truncates a long unbreakable headword so it can't push the actions off screen.
             The actions wrap when large text leaves no room for 6 letters. ch, because em ignores the text size of the phone. -->
        <!-- Level 1, so that a screen reader finds it among the words of the list -->
        <h2
          aria-level="1"
          class="ml-4 text-2xl font-semibold mb-2 min-w-[6ch] flex-1 truncate text-left max-md:text-center"
          dir={directionFor(bestHeadword?.ws)} data-ws={bestHeadword?.ws.wsId}
          title={headwordTitle}>
          {#if bestHeadword}{bestHeadword.value}<HomographNumber homographNumber={entry.homographNumber} />{:else}{headwordTitle}{/if}
        </h2>
        <div class="flex shrink-0 ms-auto">
          <NoAccessChip />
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
                bind:ref={commentsButton}
                onclick={() => toggleComments(!showComments)}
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
            <EntryMenu {entry} review={canReview && entry.id === entryId
              ? {reviewed: openWord.review?.state === ReviewState.Reviewed, mark: () => void markReviewed(), remove: () => void removeReviewMark(entryId)}
              : undefined} />
          {/if}
        </div>
      </div>
      <VariantOfLine {entry} class="px-4 pb-2 max-md:text-center md:mb-2" />
      {#if merged.state === 'merged'}
        <div class="mb-2 px-2">
          <MergedEntryAlert mergedId={entryId} into={merged.entry} unsaved={unsentTexts} onundo={undoMerge} />
        </div>
      {:else if deleted && merged.state}
        <div class="mb-2 px-2">
          <DeletedEntryAlert deletionSynced={deletedEntry.current?.deletionSynced} {restore} />
        </div>
      {/if}
      <UnsavedAlert />
      {#if features.reviews && reviewsInUse.current && openWord.review}
        <ReviewBar bind:this={reviewBar}
          {openWord}
          ready={!switchingEntry && !autosave.interrupted}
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
        <!-- scroll-pb: the browser scrolls only the typed line into view, which would leave the edge of the field cut off -->
        <ScrollArea bind:viewportRef={entryScrollViewportRef} viewportClass="scroll-pb-4" class={cn('min-w-0 grow md:pr-2')}>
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
                comments={features.comments ? subjectComments : undefined}
                onchange={(changed) => save(changed.entry)}
                ondelete={savePartDeletion} />
            {/key}
          </div>
          <NotificationRoom />
        </ScrollArea>
        <SpecialLetterRow />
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
          <div class="contents" bind:this={commentsPanel}>
            <!-- Another word, another panel: a comment started for one word must not end up on the next. -->
            <CommentDialog
              bind:open={() => showCommentDialog, (v) => void toggleComments(v)}
              {entry}
              entryDeleted={deleted}
              bind:requestedSubjectId
              unreadComments={commentSummary.unread}
              onThreadsChange={() => void commentSummary.refetch()}
              onUnreadCommentsChange={(comments) => commentSummary.setUnread(comments)}
              canShowSubject={(id) => !!editor?.canShow(id)}
              onShowSubject={(id) => editor?.show(id)}
              class={commentsDirection === 'vertical' ? 'rounded-none border-0 shadow-none' : undefined}
            />
          </div>
        </ResizablePane>
      {/if}
    </ResizablePaneGroup>
  {:else if !entryResource.loading && !deletedEntry.loading && merged.state}
    <header class="p-2 md:p-0">
      <div class="mb-2 md:mb-4 flex">
        {#if showClose && onClose}
          <XButton onclick={onClose} size="icon" />
        {/if}
        {#if deletedEntry.current}
          <h2 class="ml-4 text-2xl font-semibold min-w-0 flex-1 truncate">
            {writingSystemService.viewBestHeadwordWithHomograph(deletedEntry.current.entry, viewService.currentView)
              || unwrittenName(deletedEntry.current.entry, writingSystemService.vernacular)}
          </h2>
        {/if}
      </div>
      {#if merged.state === 'merged'}
        <div class="px-2">
          <MergedEntryAlert mergedId={entryId} into={merged.entry} onundo={undoMerge} />
        </div>
      {:else if deletedEntry.current}
        <DeletedEntryAlert deletionSynced={deletedEntry.current.deletionSynced} {restore} />
      {/if}
    </header>
    {#if merged.state === 'deleted' && !deletedEntry.current && !entryResource.error && !deletedEntry.error}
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
