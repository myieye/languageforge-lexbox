<script lang="ts">
  import {IsExtraLarge} from '$lib/hooks/is-extra-large.svelte';
  import {useMiniLcmApi} from '$lib/services/service-provider';
  import {useProjectEventBus} from '$lib/services/event-bus';
  import {useProjectContext} from '$project/project-context.svelte';
  import {AppNotification} from '$lib/notifications/notifications';
  import {ConnectionLostError, isConnectionLost, onConnectionRestored, unlessConnectionLost} from '$lib/services/backend-connection';
  import {cn} from '$lib/utils';
  import type {ICommentThread} from '$lib/dotnet-types/generated-types/MiniLcm/Models/ICommentThread';
  import NameDialog from '$lib/author/NameDialog.svelte';
  import {useCommentAuthor, useWritingSystemService} from '$project/data';
  import {useViewService} from '$lib/views/view-service.svelte';
  import type {IUserComment} from '$lib/dotnet-types/generated-types/MiniLcm/Models/IUserComment';
  import type {IEntryComments} from '$lib/dotnet-types/generated-types/MiniLcm/Models/IEntryComments';
  import type {IEntry} from '$lib/dotnet-types';
  import {ThreadStatus} from '$lib/dotnet-types/generated-types/MiniLcm/Models/ThreadStatus';
  import type {ClassValue} from 'clsx';
  import {resource, watch} from 'runed';
  import {t} from 'svelte-i18n-lingui';
  import {same} from '../merge-edit';
  import {useCommentDrafts} from './comment-drafts.svelte';
  import CommentPanel from './CommentPanel.svelte';
  import {commentSubjects, deletedSubject, type CommentSubject} from './comment-subjects';
  import type {ThreadView} from './types';
  import {tick} from 'svelte';
  import {SvelteSet} from 'svelte/reactivity';

  let {
    open = $bindable(false),
    entry,
    requestedSubjectId = $bindable(),
    unreadComments = null,
    class: className,
    onThreadsChange,
    onUnreadCommentsChange,
    canShowSubject,
    onShowSubject,
  }: {
    open: boolean;
    entry: IEntry;
    /** A meaning or example whose conversations to show, or start if there are none. Handled once. */
    requestedSubjectId?: string;
    /** When null, unread comments are fetched for the entry. When set, used as-is (no fetch). */
    unreadComments?: IUserComment[] | null;
    class?: ClassValue;
    /** After a change made here. */
    onThreadsChange?: () => void;
    onUnreadCommentsChange?: (comments: IUserComment[]) => void;
    canShowSubject?: (subjectId: string) => boolean;
    onShowSubject?: (subjectId: string) => void;
  } = $props();

  const entryId = $derived(entry.id);

  const api = useMiniLcmApi();
  const projectEventBus = useProjectEventBus();
  const projectContext = useProjectContext();
  const commentAuthor = useCommentAuthor();
  // a sync can switch the author to the Lexbox user, and the user can rename their local author
  watch(() => open, isOpen => { if (isOpen) void commentAuthor.refetch(); });
  projectEventBus.onSync(() => { if (open) void commentAuthor.refetch(); });
  // Commenters can comment but not edit the project, so resolving/reopening threads needs write access
  const canComment = $derived(!!projectContext.features.commentWrite);
  // It is stored in the comment, so entering one later doesn't help
  const needsName = $derived(!!commentAuthor.current?.id?.startsWith('anonymous:') && !commentAuthor.current.name);
  let nameDialog = $state<NameDialog>();
  const canResolve = $derived(canComment && !!projectContext.features.write);

  let saving = $state(false);
  const drafts = useCommentDrafts();
  let editingCommentId = $state<string>();
  /** What the box for a new conversation is about. Until the user opens or closes one, the latest draft shows it anyway. */
  let addingFor = $state<string | null>();
  const expandedThreadIds = new SvelteSet<string>();
  let mobileThreadId = $state<string | null>(null);

  // Track shown ids so only new arrivals animate, and only once: remounts (mobile detail view, expand) must
  // not replay it. Threads are keyed with their status so a resolve or reopen animates in its new section.
  let shownIds = new SvelteSet<string>();
  let arrivals = $state(new Set<string>());

  type LoadedComments = IEntryComments & {entryId?: string};
  const nothingLoaded: LoadedComments = {threads: [], deletedSenses: [], deletedExamples: []};
  const threadsResource = resource(
    [() => open, () => entryId],
    async ([isOpen, targetEntryId], _prev, {refetching}): Promise<LoadedComments> => {
      if (!isOpen) return nothingLoaded;
      const comments = await api.getEntryComments(targetEntryId);
      const {threads} = comments;
      const ids = threads.flatMap((t) => [`${t.id}:${t.status}`, ...(t.comments ?? []).map((c) => c.id)]);
      if (refetching) {
        arrivals = new Set([...arrivals, ...ids.filter((id) => !shownIds.has(id))]);
        // just past the 1.2s flash-highlight in app.css, so the class comes off and can't replay
        setTimeout(() => (arrivals = new Set()), 1300);
      }
      shownIds = new SvelteSet(ids);
      removeArrivedDrafts(threads);
      return {...comments, entryId: targetEntryId};
    },
    {initialValue: nothingLoaded},
  );
  /** What was sent may have arrived although the connection was lost before the answer. */
  function removeArrivedDrafts(threads: ICommentThread[]): void {
    for (const thread of threads) {
      for (const {id, text} of thread.comments ?? []) {
        for (const key of [thread.subjectId, thread.id]) {
          const draft = drafts.get(key);
          if (draft?.id !== id) continue;
          drafts.delete(key);
          if (addingFor === key) addingFor = null;
          if (draft.text === draft.sentText || same(draft.text.trim(), text)) continue;
          // typed on after sending it, so that is a change to the comment now
          drafts.writeEdit(id, draft.text);
          expandedThreadIds.add(thread.id);
        }
        const change = drafts.get(id);
        if (change?.sentText !== undefined && same(change.text.trim(), text)) cancelEditing(id);
      }
    }
  }

  onConnectionRestored(() => {
    if (open) void threadsResource.refetch();
  });

  const threadViews = $derived(threadsResource.current.threads.map((thread): ThreadView => ({thread, comments: thread.comments ?? []})));

  const writingSystemService = useWritingSystemService();
  const viewService = useViewService();
  const subjects = $derived(commentSubjects(writingSystemService, viewService.currentView, entry, threadsResource.current));
  /** Also what was deleted while someone wrote about it: they can still send that. */
  const draftSubjects = $derived.by((): CommentSubject[] => {
    const abouts = drafts.newIn(entryId);
    const writtenAbout = subjects.filter(({id}) => drafts.get(id));
    const gone = abouts.filter(({id}) => !subjects.some(subject => subject.id === id));
    return [...writtenAbout, ...gone.map(({type, id}) => deletedSubject(viewService.currentView, type, id))]
      .sort((a, b) => abouts.findIndex(({id}) => id === a.id) - abouts.findIndex(({id}) => id === b.id));
  });
  const newSubject = $derived(addingFor === undefined
    ? draftSubjects[0]
    : [...subjects, ...draftSubjects].find(({id}) => id === addingFor));
  watch(() => entryId, () => { addingFor = undefined; });

  // A meaning or example that is deleted, or comes back, isn't in the comments as they were loaded
  const partIds = $derived(entry.senses.flatMap(sense => [sense.id, ...sense.exampleSentences.map(({id}) => id)]).join());
  watch(() => partIds, () => {
    if (open && threadsResource.current.entryId === entryId) void threadsResource.refetch();
  }, {lazy: true});

  let panel = $state<CommentPanel>();
  watch(() => [requestedSubjectId, threadsResource.current.entryId, entryId] as const, ([requested, loadedId]) => {
    if (!requested || loadedId !== entryId) return;
    requestedSubjectId = undefined;
    mobileThreadId = null;
    const isAboutIt = ({subjectId, status}: ICommentThread) => subjectId === requested && status === ThreadStatus.Open;
    if (canComment && !threadsResource.current.threads.some(isAboutIt)) void startAdding(requested);
    else void tick().then(() => panel?.showSubject(requested));
  });

  async function startAdding(subjectId: string): Promise<void> {
    addingFor = subjectId;
    await tick();
    panel?.focusNewThread();
  }
  const loading = $derived(threadsResource.loading);

  const unreadResource = resource(
    [() => open, () => entryId, () => unreadComments],
    async ([isOpen, targetEntryId, externalUnread]): Promise<IUserComment[]> => {
      if (!isOpen || externalUnread !== null) return [];
      return api.getUnreadCommentsForEntry(targetEntryId);
    },
    {initialValue: [] satisfies IUserComment[]},
  );

  let localUnreadComments = $state<IUserComment[]>([]);

  function syncLocalUnreadFromSource(): void {
    if (!open) {
      localUnreadComments = [];
      return;
    }
    if (unreadComments !== null) {
      localUnreadComments = [...unreadComments];
      return;
    }
    localUnreadComments = [...unreadResource.current];
  }

  watch(
    () => [open, entryId, unreadComments, unreadResource.current] as const,
    () => {
      syncLocalUnreadFromSource();
    },
  );

  const unreadThreadIds = $derived(new Set(localUnreadComments.map((c) => c.commentThreadId)));

  async function refetchUnreadIfNeeded(): Promise<void> {
    if (open && unreadComments === null) {
      await unreadResource.refetch();
      syncLocalUnreadFromSource();
    }
  }

  // Live updates: a comment arriving via sync (or any comment change) while the panel is open should
  // refresh the visible threads and unread markers, the same way the entry list reacts to entry changes.
  projectEventBus.onCommentsChanged(({readStatusOnly}) => {
    if (!open) return;
    if (!readStatusOnly) void threadsResource.refetch();
    void refetchUnreadIfNeeded();
  });

  async function onThreadOpen(threadId: string): Promise<void> {
    if (!unreadThreadIds.has(threadId)) return;
    await api.markCommentThreadRead(threadId);
    localUnreadComments = localUnreadComments.filter((c) => c.commentThreadId !== threadId);
    onUnreadCommentsChange?.(localUnreadComments);
  }

  /** Debug only: puts a thread back in the unread state so unread handling can be re-tested. */
  async function markThreadUnread(threadId: string): Promise<void> {
    await api.markCommentThreadUnread(threadId);
    localUnreadComments = await api.getUnreadCommentsForEntry(entryId);
    onUnreadCommentsChange?.(localUnreadComments);
  }

  // Matches CommentPanel: below xl a thread opens as its own full-panel view.
  const useThreadDetail = $derived(!IsExtraLarge.value);

  function setOpen(value: boolean): void {
    open = value;
  }

  watch(
    () => open,
    (isOpen) => {
      if (isOpen) return;
      addingFor = undefined;
      editingCommentId = undefined;
      expandedThreadIds.clear();
      mobileThreadId = null;
    },
  );

  watch(
    () => useThreadDetail,
    (threadDetail) => {
      if (!threadDetail) mobileThreadId = null;
      else expandedThreadIds.clear();
    },
  );

  function onOpenChange(value: boolean): void {
    setOpen(value);
  }

  function setNewThreadText(text: string): void {
    if (!newSubject) return;
    const {type, id} = newSubject;
    addingFor = id; // or emptying a draft would close the box
    drafts.writeNew({type, id, entryId}, text);
  }

  function cancelAdding(): void {
    if (newSubject) drafts.delete(newSubject.id);
    addingFor = null;
  }

  /** Sends a draft, and deletes it once it has arrived. */
  async function send(id: string, action: () => Promise<unknown>): Promise<void> {
    saving = true;
    try {
      await unlessConnectionLost(action);
    } catch (error) {
      if (!(error instanceof ConnectionLostError)) throw error;
      AppNotification.display($t`Your comment may not have been sent. Try again when the connection is back.`, {type: 'warning', timeout: 'long'});
      return;
    } finally {
      saving = false;
    }
    drafts.delete(id);
    await threadsResource.refetch();
    await refetchUnreadIfNeeded();
    onThreadsChange?.();
  }

  async function sendNew(key: string, create: (comment: IUserComment, threadId: string) => Promise<unknown>): Promise<void> {
    // Sent before without an answer: this removes the draft if it did arrive
    if (drafts.get(key)?.sentText !== undefined && !isConnectionLost()) await threadsResource.refetch();
    // or a draft that is sent right after opening the comments goes without a name
    if (!commentAuthor.current && !isConnectionLost()) await commentAuthor.refetch();
    const draft = drafts.get(key);
    const text = draft?.text.trim();
    if (!draft || !text) return;
    if (needsName) {
      if (!await nameDialog!.ask()) return;
      void commentAuthor.refetch();
    }
    drafts.markSent(key);
    const now = new Date().toISOString();
    await send(key, () => create({id: draft.id, commentThreadId: draft.threadId, text, createdAt: now, updatedAt: now}, draft.threadId));
  }

  async function startThread(): Promise<void> {
    if (!newSubject) return;
    const subject = {subjectId: newSubject.id, subjectType: newSubject.type};
    await sendNew(subject.subjectId, async (comment, threadId) => {
      const {createdAt, updatedAt} = comment;
      await api.createCommentThread({id: threadId, ...subject, status: ThreadStatus.Open, createdAt, updatedAt}, comment);
      addingFor = null;
      expandedThreadIds.add(threadId);
    });
  }

  async function replyToThread(threadView: ThreadView): Promise<void> {
    const threadId = threadView.thread.id;
    const previousCommentId = threadView.comments.at(-1)?.id;
    await sendNew(threadId, (comment) => api.addUserComment(threadId, {...comment, commentThreadId: threadId, previousCommentId}));
  }

  async function toggleResolveThread(threadView: ThreadView): Promise<void> {
    saving = true;
    try {
      const nextStatus =
        threadView.thread.status === ThreadStatus.Closed ? ThreadStatus.Open : ThreadStatus.Closed;
      await api.setCommentThreadStatus(threadView.thread.id, nextStatus);
      await threadsResource.refetch();
      await refetchUnreadIfNeeded();
      onThreadsChange?.();
    } finally {
      saving = false;
    }
  }

  function startEditing(comment: IUserComment): void {
    editingCommentId = comment.id;
  }

  function cancelEditing(commentId: string): void {
    drafts.delete(commentId);
    if (editingCommentId === commentId) editingCommentId = undefined;
  }

  async function saveEdit(commentId: string, text: string): Promise<void> {
    const trimmed = text.trim();
    if (!trimmed) return;
    drafts.markSent(commentId);
    await send(commentId, async () => {
      await api.editUserComment(commentId, trimmed);
      editingCommentId = undefined;
    });
  }
</script>
<NameDialog bind:this={nameDialog} />
{#if open}
  <aside
    class={cn(
      'flex h-full min-h-0 w-full min-w-0 flex-col overflow-hidden rounded-lg border bg-background shadow-sm',
      className,
    )}
  >
  <CommentPanel
    bind:this={panel}
    bind:newThreadText={() => newSubject ? drafts.text(newSubject.id) : '', setNewThreadText}
    {newSubject}
    {subjects}
    otherDrafts={draftSubjects.filter(({id}) => id !== newSubject?.id)}
    onStartAdding={(id) => void startAdding(id)}
    onCancelAdding={cancelAdding}
    {canShowSubject}
    {onShowSubject}
    {expandedThreadIds}
    bind:mobileThreadId
    {canComment}
    {canResolve}
    {loading}
    {saving}
    {threadViews}
    {editingCommentId}
    {unreadThreadIds}
    {arrivals}
    onClose={() => onOpenChange(false)}
    onStartThread={startThread}
    onReply={replyToThread}
    onResolve={toggleResolveThread}
    onStartEdit={startEditing}
    onCancelEdit={cancelEditing}
    onSaveEdit={saveEdit}
    onThreadOpen={onThreadOpen}
    onMarkUnread={markThreadUnread}
  />
  </aside>
{/if}
