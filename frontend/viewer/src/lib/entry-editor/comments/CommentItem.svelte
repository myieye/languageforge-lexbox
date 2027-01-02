<script lang="ts">
  import {Button} from '$lib/components/ui/button';
  import {FormatRelativeDate} from '$lib/components/ui/format';
  import OtherText from '$lib/components/stomp/other-text.svelte';
  import {Textarea} from '$lib/components/ui/textarea';
  import type {IUserComment} from '$lib/dotnet-types/generated-types/MiniLcm/Models/IUserComment';
  import HistoryView from '$lib/history/HistoryView.svelte';
  import {reportUnsavedText} from '$lib/open-project/unsaved-text';
  import {useFeatures} from '$lib/services/feature-service';
  import {cn} from '$lib/utils';
  import {t} from 'svelte-i18n-lingui';
  import CommentAuthorAvatar from './CommentAuthorAvatar.svelte';
  import {useCommentDrafts} from './comment-drafts.svelte';
  import {slide} from 'svelte/transition';
  import {prefersReducedMotion} from 'svelte/motion';

  let {
    comment,
    canEdit,
    saving,
    editing,
    compact = false,
    arrived = false,
    onStartEdit,
    onCancelEdit,
    onSaveEdit,
  }: {
    comment: IUserComment;
    canEdit: boolean;
    saving: boolean;
    editing: boolean;
    compact?: boolean;
    arrived?: boolean;
    onStartEdit: () => void;
    onCancelEdit: () => void;
    onSaveEdit: (text: string) => void;
  } = $props();

  const features = useFeatures();
  const drafts = useCommentDrafts();
  const draftText = $derived(drafts.get(comment.id)?.text ?? comment.text);
  let showHistoryView = $state(false);

  reportUnsavedText(() => editing && draftText !== comment.text);

  const isEdited = $derived(
    new Date(comment.updatedAt).getTime() !== new Date(comment.createdAt).getTime()
  );
</script>

<article
  in:slide={{duration: arrived && !prefersReducedMotion.current ? 200 : 0}}
  class={cn('flex gap-2 rounded-md px-1.5', compact && 'pt-2.5', arrived && 'animate-flash-highlight')}
>
  <CommentAuthorAvatar
    authorName={comment.authorName}
    authorId={comment.authorId}
    size={compact ? 'sm' : 'md'}
  />
  <div class="min-w-0 flex-1">
    <div class="mb-0.5 flex items-center gap-1.5">
      <span class="truncate text-[0.8125rem] font-semibold">
        {comment.authorName || $t`(unknown)`}
      </span>
      <div class="ms-auto flex shrink-0 items-center gap-1 text-[0.6875rem] text-muted-foreground">
        <FormatRelativeDate
          class="shrink-0"
          date={comment.createdAt}
          maxUnits={1}
          smallestUnit="minutes"
          options={{style: 'narrow'}}
          live={30_000}
          showActualDate
          actualDateOptions={{dateStyle: 'medium', timeStyle: 'short'}}
        />
        {#if isEdited}
          {#if features.history}
            <button
              type="button"
              class="cursor-pointer underline-offset-2 hover:underline"
              onclick={() => (showHistoryView = true)}
            >
              {$t`(edited)`}
            </button>
            <HistoryView bind:open={showHistoryView} id={comment.id} hideEntryActions />
          {:else}
            <span>{$t`(edited)`}</span>
          {/if}
        {/if}
      </div>
    </div>

    {#if editing}
      <div class="flex flex-col gap-1.5">
        <Textarea
          bind:value={() => draftText, (text) => drafts.writeEdit(comment.id, text, comment.text)}
          aria-label={$t`Edit comment`}
          rows={3}
          dir="auto"
          disabled={saving}
          class="max-h-40 overflow-y-auto text-[0.8125rem]"
        />
        <!-- Always there, as in replaced-text-note -->
        <div role="status" class="contents">
          <OtherText text={drafts.newerText(comment)} class="max-h-40 overflow-y-auto whitespace-pre-wrap" />
        </div>
        <div class="flex gap-1.5">
          <Button size="sm" onclick={() => onSaveEdit(draftText)} disabled={!draftText.trim()} loading={saving}>
            {$t`Save`}
          </Button>
          <Button variant="outline" size="sm" onclick={onCancelEdit} disabled={saving}>
            {$t`Cancel`}
          </Button>
        </div>
      </div>
    {:else}
      <p dir="auto" class={cn('m-0 text-[0.8125rem] leading-relaxed break-words whitespace-pre-wrap', !comment.text && 'text-muted-foreground')}>
        {comment.text || $t`Empty comment`}
      </p>
      {#if canEdit}
        <Button
          variant="ghost"
          size="xs"
          class="mt-0.5 h-5 px-1 text-[0.6875rem] text-muted-foreground"
          onclick={onStartEdit}
          disabled={saving}
        >
          {$t`Edit`}
        </Button>
      {/if}
    {/if}
  </div>
</article>
