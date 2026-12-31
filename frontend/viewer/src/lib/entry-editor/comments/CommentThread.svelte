<script lang="ts">
  import {Button} from '$lib/components/ui/button';
  import * as Collapsible from '$lib/components/ui/collapsible';
  import {Icon} from '$lib/components/ui/icon';
  import * as Tooltip from '$lib/components/ui/tooltip';
  import type {IUserComment} from '$lib/dotnet-types/generated-types/MiniLcm/Models/IUserComment';
  import {ThreadStatus} from '$lib/dotnet-types/generated-types/MiniLcm/Models/ThreadStatus';
  import {cn} from '$lib/utils';
  import {t} from 'svelte-i18n-lingui';
  import CommentAuthorAvatar from './CommentAuthorAvatar.svelte';
  import CommentItem from './CommentItem.svelte';
  import CommentReplyInput from './CommentReplyInput.svelte';
  import DevContent from '$lib/layout/DevContent.svelte';
  import {useCommentDrafts} from './comment-drafts.svelte';
  import {isOwnComment, useCommentAuthor} from '$project/data';
  import type {ThreadView} from './types';
  import {slide} from 'svelte/transition';
  import {prefersReducedMotion} from 'svelte/motion';

  let {
    threadView,
    subject,
    canComment,
    canResolve,
    saving,
    editingCommentId,
    expanded = false,
    hasUnread = false,
    arrivals = new Set<string>(),
    onToggle,
    onResolve,
    onReply,
    onStartEdit,
    onCancelEdit,
    onSaveEdit,
    onMarkUnread,
  }: {
    threadView: ThreadView;
    /** Given where no heading says what it is about. */
    subject?: string;
    canComment: boolean;
    canResolve: boolean;
    saving: boolean;
    editingCommentId?: string;
    expanded?: boolean;
    hasUnread?: boolean;
    arrivals?: Set<string>;
    onToggle: () => void;
    onResolve: () => void;
    onReply: (text: string) => void | Promise<void>;
    onStartEdit: (comment: IUserComment) => void;
    onCancelEdit: (commentId: string) => void;
    onSaveEdit: (commentId: string, text: string) => void;
    /** Debug only: puts the thread back in the unread state. */
    onMarkUnread?: () => void;
  } = $props();

  const commentAuthor = useCommentAuthor();

  // A new thread animates as one block; a comment animates itself, or the collapsed thread hiding it.
  const threadArrived = $derived(arrivals.has(`${threadView.thread.id}:${threadView.thread.status}`));
  const flash = $derived(
    threadArrived || (!expanded && threadView.comments.some((c) => arrivals.has(c.id))),
  );

  const resolved = $derived(threadView.thread.status === ThreadStatus.Closed);
  const firstComment = $derived(threadView.comments[0]);
  const replyCount = $derived(Math.max(0, threadView.comments.length - 1));

  const drafts = useCommentDrafts();
  const hasDraft = $derived([threadView.thread, ...threadView.comments].some(({id}) => drafts.get(id)));

  function onOpenChange(next: boolean): void {
    if (next !== expanded) onToggle();
  }
</script>

<section
  data-thread-id={threadView.thread.id}
  in:slide={{duration: threadArrived && !prefersReducedMotion.current ? 250 : 0}}
  class={cn(
    'shrink-0 overflow-hidden rounded-lg border border-border',
    resolved ? 'opacity-65' : 'border-l-[3px] border-l-primary bg-card',
    flash && 'animate-flash-highlight',
  )}
>
  <Collapsible.Root open={expanded} onOpenChange={onOpenChange}>
    <div class="flex items-center gap-2 pe-3.5">
      <!-- Open, it shows only the initials: the text is below -->
      <Collapsible.Trigger
        aria-label={expanded && firstComment ? [firstComment.authorName, firstComment.text].filter(Boolean).join(': ') : undefined}
        class="flex min-w-0 flex-1 cursor-pointer items-center gap-2 self-stretch py-2.5 ps-3.5 text-start [&[data-state=open]>.i-mdi-chevron-down]:rotate-180"
      >
        {#if firstComment}
          <CommentAuthorAvatar
            authorName={firstComment.authorName}
            authorId={firstComment.authorId}
            size="sm"
          />
        {/if}
        <div class="min-w-0 flex-1">
          {#if subject}
            <p dir="auto" class="m-0 truncate text-xs font-medium">{subject}</p>
          {/if}
          {#if !expanded && firstComment}
            <p class="m-0 truncate text-xs text-muted-foreground">
              {firstComment.text}
            </p>
          {/if}
        </div>
        {#if !expanded && hasDraft}
          <span class="shrink-0 text-[0.6875rem] text-primary">{$t`Draft`}</span>
        {/if}
        {#if !expanded && replyCount > 0}
          <span class="shrink-0 text-[0.6875rem] text-muted-foreground">
            {replyCount === 1 ? $t`1 reply` : $t`${replyCount} replies`}
          </span>
        {/if}
        {#if hasUnread}
          <span
            class="size-2 shrink-0 rounded-full bg-primary"
            aria-label={$t`Unread`}
            title={$t`Unread`}
          ></span>
        {/if}
        <Icon
          icon="i-mdi-chevron-down"
          class="size-4 shrink-0 text-muted-foreground transition-transform"
        />
      </Collapsible.Trigger>
      <DevContent>
        <Button
          variant="outline"
          size="icon-xs"
          class="size-6 shrink-0"
          aria-label="Mark unread (dev)"
          title="Mark unread (dev)"
          icon="i-mdi-email-mark-as-unread"
          iconProps={{class: 'size-3.5'}}
          disabled={saving}
          onclick={() => onMarkUnread?.()}
        />
      </DevContent>
      {#if canResolve}
      <Tooltip.Root>
        <Tooltip.Trigger>
          {#snippet child({props})}
            <Button
              variant="outline"
              size="icon-xs"
              class={cn(
                'my-2.5 size-6 shrink-0',
                resolved
                  ? 'text-muted-foreground'
                  : 'border-primary text-primary hover:bg-primary/10 hover:text-primary',
              )}
              aria-label={resolved ? $t`Reopen` : $t`Resolve`}
              icon={resolved ? 'i-mdi-restore' : 'i-mdi-check-bold'}
              iconProps={{class: 'size-3.5'}}
              disabled={saving}
              {...props}
              onclick={() => onResolve()}
            />
          {/snippet}
        </Tooltip.Trigger>
        <Tooltip.Content>
          {resolved ? $t`Reopen` : $t`Resolve`}
        </Tooltip.Content>
      </Tooltip.Root>
      {/if}
    </div>

    <Collapsible.Content class="overflow-hidden">
      <div class="border-t border-border px-2 pt-2.5 pb-3">
        <div class="flex flex-col">
          {#each threadView.comments as comment, index (comment.id)}
            <CommentItem
              {comment}
              compact={index > 0}
              arrived={!threadArrived && arrivals.has(comment.id)}
              canEdit={isOwnComment(commentAuthor.current, comment.authorId)}
              {saving}
              editing={editingCommentId === comment.id || !!drafts.get(comment.id)}
              onStartEdit={() => onStartEdit(comment)}
              onCancelEdit={() => onCancelEdit(comment.id)}
              onSaveEdit={(text) => onSaveEdit(comment.id, text)}
            />
          {/each}
        </div>

        {#if canComment && !resolved}
          <div class="mt-2.5 border-t border-border px-1.5 pt-2.5">
            <CommentReplyInput
              bind:value={() => drafts.text(threadView.thread.id), (text) => drafts.write(threadView.thread.id, text)}
              {saving} onSubmit={onReply} />
          </div>
        {/if}
      </div>
    </Collapsible.Content>
  </Collapsible.Root>
</section>
