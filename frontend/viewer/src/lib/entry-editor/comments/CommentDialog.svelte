<script lang="ts">
  import {IsExtraLarge} from '$lib/hooks/is-extra-large.svelte';
  import {useMiniLcmApi} from '$lib/services/service-provider';
  import {useProjectEventBus} from '$lib/services/event-bus';
  import {useProjectContext} from '$project/project-context.svelte';
  import {AppNotification} from '$lib/notifications/notifications';
  import {ConnectionLostError, onConnectionRestored, unlessConnectionLost} from '$lib/services/backend-connection';
  import {cn, randomId} from '$lib/utils';
  import type {ICommentThread} from '$lib/dotnet-types/generated-types/MiniLcm/Models/ICommentThread';
  import type {IUserComment} from '$lib/dotnet-types/generated-types/MiniLcm/Models/IUserComment';
  import type {SubjectType} from '$lib/dotnet-types/generated-types/MiniLcm/Models/SubjectType';
  import {ThreadStatus} from '$lib/dotnet-types/generated-types/MiniLcm/Models/ThreadStatus';
  import type {ClassValue} from 'clsx';
  import {resource, watch} from 'runed';
  import {t} from 'svelte-i18n-lingui';
  import {useCommentDrafts} from './comment-drafts.svelte';
  import CommentPanel from './CommentPanel.svelte';
  import type {ThreadView} from './types';
  import {SvelteSet} from 'svelte/reactivity';

  let {
    open = $bindable(false),
    subjectType,
    subjectId,
    unreadComments = null,
    class: className,
    onUnreadCommentsChange,
  }: {
    open: boolean;
    subjectType: SubjectType;
    subjectId: string;
    /** When null, unread comments are fetched for the subject. When set, used as-is (no fetch). */
    unreadComments?: IUserComment[] | null;
    class?: ClassValue;
    onUnreadCommentsChange?: (comments: IUserComment[]) => void;
  } = $props();

  const api = useMiniLcmApi();
  const projectEventBus = useProjectEventBus();
  const projectContext = useProjectContext();
  const currentUserId = $derived(projectContext.projectData?.lastUserId);
  // Commenters can comment but not edit the project, so resolving/reopening threads needs write access
  const canComment = $derived(Boolean(currentUserId) && !!projectContext.features.commentWrite);
  const canResolve = $derived(canComment && !!projectContext.features.write);

  let saving = $state(false);
  const drafts = useCommentDrafts();
  let editingCommentId = $state<string>();
  /** The word for which the user opened the box for a new conversation. One with a draft shows it anyway. */
  let addingFor = $state<string>();
  const expandedThreadIds = new SvelteSet<string>();
  let mobileThreadId = $state<string | null>(null);

  // Track shown ids so only new arrivals animate, and only once: remounts (mobile detail view, expand) must
  // not replay it. Threads are keyed with their status so a resolve or reopen animates in its new section.
  let shownIds = new SvelteSet<string>();
  let arrivals = $state(new Set<string>());

  const threadsResource = resource(
    [() => open, () => subjectType, () => subjectId],
    async ([isOpen, targetSubjectType, targetSubjectId], _prev, {refetching}): Promise<ThreadView[]> => {
      if (!isOpen) return [];
      const threads = await api.getCommentThreads(targetSubjectType, targetSubjectId, true);
      const ids = threads.flatMap((t) => [`${t.id}:${t.status}`, ...(t.comments ?? []).map((c) => c.id)]);
      if (refetching) {
        arrivals = new Set([...arrivals, ...ids.filter((id) => !shownIds.has(id))]);
        // just past the 1.2s flash-highlight in app.css, so the class comes off and can't replay
        setTimeout(() => (arrivals = new Set()), 1300);
      }
      shownIds = new SvelteSet(ids);
      deleteArrivedDrafts(targetSubjectId, threads);
      return threads.map((thread) => ({thread, comments: thread.comments ?? []}));
    },
    {initialValue: [] satisfies ThreadView[]},
  );
  /** What was sent may have arrived although the connection was lost before the answer. */
  function deleteArrivedDrafts(subject: string, threads: ICommentThread[]): void {
    const comments = threads.flatMap((thread) => thread.comments ?? []);
    const arrived = new Set([...threads, ...comments].map(({id}) => id));
    for (const id of [subject, ...arrived]) {
      const draft = drafts.get(id);
      if (!draft || !arrived.has(draft.id)) continue;
      drafts.delete(id);
      if (addingFor === id) addingFor = undefined;
    }
    for (const {id, text} of comments) {
      if (drafts.get(id)?.text.trim() === text) drafts.delete(id);
    }
  }

  onConnectionRestored(() => {
    if (open) void threadsResource.refetch();
  });

  const threadViews = $derived(threadsResource.current);
  const loading = $derived(threadsResource.loading);

  const unreadResource = resource(
    [() => open, () => subjectType, () => subjectId, () => unreadComments],
    async ([isOpen, targetSubjectType, targetSubjectId, externalUnread]): Promise<IUserComment[]> => {
      if (!isOpen || externalUnread !== null) return [];
      return api.getUnreadCommentsForSubject(targetSubjectType, targetSubjectId);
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
    () => [open, subjectType, subjectId, unreadComments, unreadResource.current] as const,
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
  projectEventBus.onCommentsChanged(() => {
    if (!open) return;
    void threadsResource.refetch();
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
    localUnreadComments = await api.getUnreadCommentsForSubject(subjectType, subjectId);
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

  /** Sends a draft, and deletes it once it has arrived. */
  async function send(id: string, action: () => Promise<unknown>): Promise<void> {
    saving = true;
    try {
      await unlessConnectionLost(action);
    } catch (error) {
      if (!(error instanceof ConnectionLostError)) throw error;
      AppNotification.display($t`Your comment was not sent. You can send it again when the connection is back.`, {type: 'warning', timeout: 'long'});
      return;
    } finally {
      saving = false;
    }
    drafts.delete(id);
    await threadsResource.refetch();
    await refetchUnreadIfNeeded();
  }

  async function startThread(): Promise<void> {
    const subject = {subjectId, subjectType};
    const draft = drafts.get(subjectId);
    const text = draft?.text.trim();
    if (!draft || !text) return;

    const now = new Date().toISOString();
    const times = {createdAt: now, updatedAt: now};
    await send(subject.subjectId, async () => {
      await api.createCommentThread(
        {id: draft.id, ...subject, status: ThreadStatus.Open, ...times},
        {id: randomId(), commentThreadId: draft.id, text, ...times},
      );
      addingFor = undefined;
      expandedThreadIds.add(draft.id);
    });
  }

  async function replyToThread(threadView: ThreadView): Promise<void> {
    const threadId = threadView.thread.id;
    const draft = drafts.get(threadId);
    const text = draft?.text.trim();
    if (!draft || !text) return;

    const now = new Date().toISOString();
    await send(threadId, () => api.addUserComment(threadId, {
      id: draft.id,
      commentThreadId: threadId,
      previousCommentId: threadView.comments.at(-1)?.id,
      text,
      createdAt: now,
      updatedAt: now,
    }));
  }

  async function toggleResolveThread(threadView: ThreadView): Promise<void> {
    saving = true;
    try {
      const nextStatus =
        threadView.thread.status === ThreadStatus.Closed ? ThreadStatus.Open : ThreadStatus.Closed;
      await api.setCommentThreadStatus(threadView.thread.id, nextStatus);
      await threadsResource.refetch();
      await refetchUnreadIfNeeded();
    } finally {
      saving = false;
    }
  }

  function startEditing(comment: IUserComment): void {
    editingCommentId = comment.id;
  }

  function cancelEditing(commentId: string): void {
    drafts.delete(commentId);
    editingCommentId = undefined;
  }

  async function saveEdit(commentId: string, text: string): Promise<void> {
    const trimmed = text.trim();
    if (!trimmed) return;
    await send(commentId, async () => {
      await api.editUserComment(commentId, trimmed);
      editingCommentId = undefined;
    });
  }
</script>
{#if open}
  <aside
    class={cn(
      'flex h-full min-h-0 w-full min-w-0 flex-col overflow-hidden rounded-lg border bg-background shadow-sm',
      className,
    )}
  >
  <CommentPanel
    bind:newThreadText={() => drafts.text(subjectId), (text) => drafts.write(subjectId, text)}
    bind:addingComment={() => addingFor === subjectId || !!drafts.get(subjectId), (adding) => (addingFor = adding ? subjectId : undefined)}
    {expandedThreadIds}
    bind:mobileThreadId
    {canComment}
    {canResolve}
    {loading}
    {saving}
    {threadViews}
    {editingCommentId}
    {currentUserId}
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
