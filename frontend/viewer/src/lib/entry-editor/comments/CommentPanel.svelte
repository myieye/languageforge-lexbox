<script lang="ts">
  import {reportUnsavedText} from '$lib/open-project/unsaved-text';
  import {Button, XButton} from '$lib/components/ui/button';
  import * as Collapsible from '$lib/components/ui/collapsible';
  import {Icon} from '$lib/components/ui/icon';
  import {Textarea} from '$lib/components/ui/textarea';
  import type {IUserComment} from '$lib/dotnet-types/generated-types/MiniLcm/Models/IUserComment';
  import {ThreadStatus} from '$lib/dotnet-types/generated-types/MiniLcm/Models/ThreadStatus';
  import {IsExtraLarge} from '$lib/hooks/is-extra-large.svelte';
  import {cn} from '$lib/utils';
  import {isOwnComment, useCommentAuthor} from '$project/data';
  import {t} from 'svelte-i18n-lingui';
  import CommentAuthorAvatar from './CommentAuthorAvatar.svelte';
  import CommentItem from './CommentItem.svelte';
  import CommentReplyInput from './CommentReplyInput.svelte';
  import CommentThread from './CommentThread.svelte';
  import {useCommentDrafts} from './comment-drafts.svelte';
  import type {ThreadView} from './types';
  import {canStartAbout, type CommentSubject} from './comment-subjects';
  import {SubjectType} from '$lib/dotnet-types/generated-types/MiniLcm/Models/SubjectType';
  import {tick} from 'svelte';
  import {slide} from 'svelte/transition';
  import {SvelteSet} from 'svelte/reactivity';

  let {
    canComment,
    canStart = canComment,
    canResolve,
    loading,
    saving,
    threadViews,
    newThreadText = $bindable(''),
    editingCommentId,
    newSubject,
    subjects,
    otherDrafts,
    onStartAdding,
    onCancelAdding,
    canShowSubject,
    onShowSubject,
    expandedThreadIds = new SvelteSet<string>(),
    mobileThreadId = $bindable<string | null>(null),
    arrivals = new Set<string>(),
    onClose,
    onStartThread,
    onReply,
    onResolve,
    onStartEdit,
    onCancelEdit,
    onSaveEdit,
    unreadThreadIds = new Set<string>(),
    onThreadOpen,
    onMarkUnread,
  }: {
    canComment: boolean;
    /** Not on a deleted word. What was typed before can still be sent */
    canStart?: boolean;
    canResolve: boolean;
    loading: boolean;
    saving: boolean;
    threadViews: ThreadView[];
    newThreadText?: string;
    editingCommentId?: string;
    /** What the box for a new conversation is about. No box without it. */
    newSubject?: CommentSubject;
    /** Of the entry, in order. The first is the word itself. */
    subjects: CommentSubject[];
    /** What else has an unsent new conversation. */
    otherDrafts: CommentSubject[];
    onStartAdding: (subjectId: string) => void;
    onCancelAdding: () => void;
    canShowSubject?: (subjectId: string) => boolean;
    onShowSubject?: (subjectId: string) => void;
    expandedThreadIds?: SvelteSet<string>;
    mobileThreadId?: string | null;
    unreadThreadIds?: Set<string>;
    arrivals?: Set<string>;
    onClose?: () => void;
    onStartThread: () => void;
    onReply: (threadView: ThreadView, text: string) => void | Promise<void>;
    onResolve: (threadView: ThreadView) => void | Promise<void>;
    onStartEdit: (comment: IUserComment) => void;
    onCancelEdit: (commentId: string) => void;
    onSaveEdit: (commentId: string, text: string) => void;
    onThreadOpen?: (threadId: string) => void | Promise<void>;
    /** Debug only: puts the thread back in the unread state. */
    onMarkUnread?: (threadId: string) => void | Promise<void>;
  } = $props();

  const commentAuthor = useCommentAuthor();
  const drafts = useCommentDrafts();

  reportUnsavedText(() => !!newThreadText.trim());

  const openThreads = $derived(threadViews.filter((tv) => tv.thread.status === ThreadStatus.Open));
  const resolvedThreads = $derived(threadViews.filter((tv) => tv.thread.status === ThreadStatus.Closed));
  const unreadResolvedThreads = $derived(resolvedThreads.filter((tv) => unreadThreadIds.has(tv.thread.id)));
  const groups = $derived(subjects
    .map((subject) => ({subject, threads: openThreads.filter((tv) => tv.thread.subjectId === subject.id)}))
    .filter(({threads}) => threads.length));
  /** Comments on the word alone need no headings */
  const showSubjects = $derived(threadViews.some((tv) => tv.thread.subjectType !== SubjectType.Entry));
  function subjectOf({thread}: ThreadView): CommentSubject | undefined {
    return subjects.find(({id}) => id === thread.subjectId);
  }
  const mobileThreadView = $derived(
    mobileThreadId ? threadViews.find((tv) => tv.thread.id === mobileThreadId) : undefined,
  );
  const mobileResolved = $derived(mobileThreadView?.thread.status === ThreadStatus.Closed);
  /** Full-area thread detail when the panel is narrow (stacked layout), vs in-place expand beside the entry */
  const useThreadDetail = $derived(!IsExtraLarge.value);
  const showThreadDetail = $derived(useThreadDetail && Boolean(mobileThreadView));

  let bodyHeight = $state(0);
  let newThreadHeight = $state(0);
  /** On a low screen a new comment leaves no room to scroll the conversations by themselves */
  const scrollsAsOne = $derived(!showThreadDetail && !!newSubject && bodyHeight - newThreadHeight < 96);

  function toggleExpanded(threadId: string): void {
    if (useThreadDetail) {
      mobileThreadId = threadId;
      void onThreadOpen?.(threadId);
      return;
    }
    if (expandedThreadIds.has(threadId)) expandedThreadIds.delete(threadId);
    else {
      expandedThreadIds.add(threadId);
      void onThreadOpen?.(threadId);
    }
  }

  function startAdding(): void {
    onStartAdding(subjects[0].id);
  }

  let panelRef = $state<HTMLElement>();
  let newThreadRef = $state<HTMLTextAreaElement | null>(null);
  let newThreadBox = $state<HTMLElement>();
  let resolvedOpen = $state(false);

  export function focusNewThread(): void {
    newThreadRef?.focus();
  }

  /** The box it was written in is gone, and the focus with it. Not if the user is somewhere else already. */
  export function focusStartedThread(threadId: string): void {
    const focused = document.activeElement;
    if (focused && focused !== document.body && !newThreadBox?.contains(focused)) return;
    panelRef?.querySelector<HTMLElement>(`[data-thread-id="${CSS.escape(threadId)}"] button`)?.focus();
  }

  /** The conversation goes to the resolved ones, or back, and its button with it */
  async function resolve(threadView: ThreadView): Promise<void> {
    await onResolve(threadView);
    await tick();
    if (document.activeElement !== document.body) return;
    const thread = panelRef?.querySelector<HTMLElement>(`[data-thread-id="${CSS.escape(threadView.thread.id)}"] button`);
    // The list of the resolved ones is closed at first
    (thread?.checkVisibility() ? thread : panelRef?.querySelector<HTMLElement>('[data-resolved-toggle]'))?.focus();
  }

  /** Brings the conversations about something into view: the open ones, or else those that were resolved. Unread ones are shown either way. */
  export async function showSubject(subjectId: string): Promise<void> {
    if (!groups.some(({subject}) => subject.id === subjectId) || unreadResolvedThreads.some((tv) => tv.thread.subjectId === subjectId)) {
      resolvedOpen = true;
      await tick();
    }
    const element = panelRef?.querySelector<HTMLElement>(`[data-subject-id="${CSS.escape(subjectId)}"]`);
    element?.scrollIntoView({block: 'start'});
    element?.querySelector<HTMLElement>('[tabindex]')?.focus({preventScroll: true});
  }

  function submitNewThread(): void {
    if (!newThreadText.trim()) return;
    onStartThread();
  }

  function backFromMobileDetail(): void {
    mobileThreadId = null;
  }
</script>

{#snippet thread(threadView: ThreadView, subject?: string)}
  <CommentThread
    {threadView}
    {subject}
    {canComment}
    {canResolve}
    {saving}
    {editingCommentId}
    {arrivals}
    hasUnread={unreadThreadIds.has(threadView.thread.id)}
    expanded={!useThreadDetail && expandedThreadIds.has(threadView.thread.id)}
    onToggle={() => toggleExpanded(threadView.thread.id)}
    onResolve={() => void resolve(threadView)}
    onMarkUnread={() => void onMarkUnread?.(threadView.thread.id)}
    onReply={(text) => onReply(threadView, text)}
    {onStartEdit}
    {onCancelEdit}
    {onSaveEdit}
  />
{/snippet}

<div bind:this={panelRef} class="flex h-full min-h-0 flex-col overflow-hidden bg-background">
  {#if !showThreadDetail}
    <div class="flex shrink-0 flex-wrap items-center justify-between gap-2 border-b border-border px-4 py-2.5">
      <div class="flex items-center gap-2">
        {#if onClose}
          <XButton class="size-6" onclick={onClose} />
        {/if}
        <h2 class="text-sm font-semibold">{$t`Comments`}</h2>
      </div>
      <div class="flex items-center gap-1.5">
        {#if canStart}
          <Button size="xs" icon="i-mdi-plus" class="h-7 px-2.5 text-xs" onclick={startAdding}>
            {$t`Start a conversation`}
          </Button>
        {/if}
      </div>
    </div>
  {/if}

  <div bind:clientHeight={bodyHeight} class="flex min-h-0 flex-1 flex-col overflow-y-auto">
    {#if !showThreadDetail}
      {#if newSubject}
        <div bind:this={newThreadBox} bind:clientHeight={newThreadHeight} class="shrink-0 border-b border-border px-3.5 py-3" transition:slide>
          {#if canComment}
            <div class="flex items-start gap-2">
              <CommentAuthorAvatar authorName={commentAuthor.current?.name} authorId={commentAuthor.current?.id} size="md" class="mt-1 shrink-0" />
              <div class="flex flex-1 flex-col gap-1.5">
                <p dir="auto" class="truncate text-xs text-muted-foreground" title={newSubject.label}>{$t`About: ${newSubject.label}`}</p>
                <Textarea
                  autofocus={!newThreadText}
                  bind:ref={newThreadRef}
                  aria-label={$t`About: ${newSubject.label}`}
                  bind:value={newThreadText}
                  placeholder={$t`Start a conversation...`}
                  rows={3}
                  dir="auto"
                  disabled={saving}
                  class="max-h-40 overflow-y-auto text-sm"
                  onkeydown={(e) => {
                    if (e.key === 'Enter' && (e.metaKey || e.ctrlKey)) {
                      e.preventDefault();
                      submitNewThread();
                    }
                  }}
                />
                <div class="flex justify-end gap-1.5">
                  <Button variant="outline" size="sm" onclick={onCancelAdding} disabled={saving}>
                    {$t`Cancel`}
                  </Button>
                  <Button size="sm" onclick={submitNewThread} disabled={!newThreadText.trim()} loading={saving}>
                    {$t`Comment`}
                  </Button>
                </div>
              </div>
            </div>
          {:else}
            <p class="rounded-md border border-dashed p-3 text-sm text-muted-foreground">
              {$t`Sign in to add comments.`}
            </p>
          {/if}
        </div>
      {/if}
    {/if}

    {#if showThreadDetail && mobileThreadView}
      <div class="flex h-full min-h-0 flex-col overflow-hidden">
        <div class="flex shrink-0 items-center gap-2.5 border-b border-border px-3.5 py-2.5">
          <Button
            variant="ghost"
            size="xs"
            class="h-7 px-2 text-[0.8125rem]"
            icon="i-mdi-arrow-left"
            onclick={backFromMobileDetail}
          >
            {$t`Back`}
          </Button>
          {#if canResolve}
          <Button
            variant="outline"
            size="xs"
            class={cn(
              'ms-auto h-7 shrink-0 px-2.5 text-[0.6875rem]',
              !mobileResolved && 'border-primary text-primary hover:bg-primary/10 hover:text-primary',
            )}
            icon={mobileResolved ? 'i-mdi-restore' : 'i-mdi-check-bold'}
            onclick={() => onResolve(mobileThreadView)}
            disabled={saving}
          >
            {mobileResolved ? $t`Reopen` : $t`Resolve`}
          </Button>
          {/if}
        </div>

        {#if showSubjects}
          <p dir="auto" class="shrink-0 truncate border-b border-border px-3.5 py-1.5 text-[0.8125rem] font-medium text-muted-foreground">
            {subjectOf(mobileThreadView)?.label}
          </p>
        {/if}
        <div class="min-h-0 flex-1 overflow-y-auto px-2 py-3.5">
          <div class="flex flex-col">
            {#each mobileThreadView.comments as comment, index (comment.id)}
              <CommentItem
                {comment}
                compact={index > 0}
                arrived={arrivals.has(comment.id)}
                canEdit={isOwnComment(commentAuthor.current, comment.authorId)}
                {saving}
                editing={editingCommentId === comment.id || !!drafts.get(comment.id)}
                onStartEdit={() => onStartEdit(comment)}
                onCancelEdit={() => onCancelEdit(comment.id)}
                onSaveEdit={(text) => onSaveEdit(comment.id, text)}
              />
            {/each}
          </div>
        </div>

        {#if canComment && !mobileResolved}
          <div class="shrink-0 border-t border-border px-3.5 py-2.5">
            <CommentReplyInput
              variant="inline"
              bind:value={() => drafts.text(mobileThreadView.thread.id), (text) => drafts.write(mobileThreadView.thread.id, text)}
              {saving}
              onSubmit={(text) => onReply(mobileThreadView, text)}
            />
          </div>
        {/if}
      </div>
    {:else}
      <div class={scrollsAsOne ? 'shrink-0' : 'min-h-0 flex-1 overflow-y-auto'}>
        {#if canComment}
          {#each otherDrafts as subject (subject.id)}
            <button type="button" onclick={() => onStartAdding(subject.id)}
              class="flex w-full cursor-pointer items-center gap-2 border-b border-border px-4 py-2 text-start text-xs hover:bg-accent">
              <span class="shrink-0 text-primary">{$t`Draft`}</span>
              <span dir="auto" class="min-w-0 flex-1 truncate">{subject.label}</span>
            </button>
          {/each}
        {/if}
        <div class="flex flex-col gap-2.5 p-3">
          {#if loading && !threadViews.length}
            <p class="pt-8 text-center text-[0.8125rem] text-muted-foreground">{$t`Loading comments...`}</p>
          {:else}
            {#if openThreads.length === 0}
              <p class="pt-8 text-center text-[0.8125rem] text-muted-foreground">{$t`No open conversations`}</p>
            {:else}
              {#each groups as {subject, threads} (subject.id)}
                {#if showSubjects}
                  <div class="flex items-center gap-1 not-first:mt-1.5" data-subject-id={subject.id}>
                    <h3 dir="auto" tabindex="-1" class="min-w-0 flex-1 text-[0.8125rem] font-medium text-muted-foreground outline-none">
                      {#if onShowSubject && canShowSubject?.(subject.id)}
                        <button type="button" title={subject.label} onclick={() => onShowSubject(subject.id)}
                          class="block max-w-full cursor-pointer truncate py-1 text-start underline-offset-2 hover:underline">
                          {subject.label}
                        </button>
                      {:else}
                        <span title={subject.label} class="block truncate py-1">{subject.label}</span>
                      {/if}
                    </h3>
                    {#if canStart && !subject.deleted && canStartAbout(subject.type)}
                      <Button variant="ghost" size="icon-xs" icon="i-mdi-plus" class="text-muted-foreground"
                        title={$t`Start a conversation`}
                        aria-label={`${$t`Start a conversation`}: ${subject.label}`}
                        onclick={() => onStartAdding(subject.id)} />
                    {/if}
                  </div>
                {/if}
                {#each threads as threadView (threadView.thread.id)}
                  {@render thread(threadView)}
                {/each}
              {/each}
            {/if}
            {#if resolvedThreads.length > 0}
              <Collapsible.Root bind:open={resolvedOpen} class={cn(openThreads.length > 0 && 'mt-1')}>
                <Collapsible.Trigger
                  data-resolved-toggle
                  class="flex cursor-pointer items-center gap-1 text-[0.6875rem] text-muted-foreground [&[data-state=open]>.i-mdi-chevron-down]:rotate-180"
                >
                  <Icon
                    icon="i-mdi-chevron-down"
                    class="size-3.5 shrink-0 transition-transform"
                  />
                  {$t`${resolvedThreads.length} resolved`}
                  {#if unreadResolvedThreads.length}
                    <span class="size-2 shrink-0 rounded-full bg-primary" aria-label={$t`Unread`} title={$t`Unread`}></span>
                  {/if}
                </Collapsible.Trigger>
                <Collapsible.Content class="overflow-hidden">
                  <div class="mt-2.5 flex flex-col gap-2.5">
                    {#each resolvedThreads as threadView (threadView.thread.id)}
                      <div data-subject-id={threadView.thread.subjectId}>
                      {@render thread(threadView, showSubjects ? subjectOf(threadView)?.label : undefined)}
                      </div>
                    {/each}
                  </div>
                </Collapsible.Content>
              </Collapsible.Root>
            {/if}
          {/if}
        </div>
      </div>
    {/if}
  </div>
</div>
