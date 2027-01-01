<script module lang="ts">
  /** With the time of the mark, which another reviewer's mark replaces */
  export type LastMarked = {id: string, headword: string, reviewedAt?: string};
</script>

<script lang="ts">
  import {slide} from 'svelte/transition';
  import {plural, t} from 'svelte-i18n-lingui';
  import {resource, watch} from 'runed';
  import {Button} from '$lib/components/ui/button';
  import {FormatDate, formatDate} from '$lib/components/ui/format';
  import {Icon} from '$lib/components/ui/icon';
  import {ReviewState} from '$lib/dotnet-types';
  import AuthorLabel from '$lib/activity/AuthorLabel.svelte';
  import KeptAfterMergeNote from '$lib/merge/KeptAfterMergeNote.svelte';
  import ChangeSummary from '$lib/activity/ChangeSummary.svelte';
  import {summarizeActivity} from '$lib/activity/change-summary';
  import {useHistoryService} from '$lib/services/history-service';
  import {useViewService} from '$lib/views/view-service.svelte';
  import {pt} from '$lib/views/view-text';
  import {useWritingSystemService} from '$project/data';
  import {isolated} from './isolated';
  import type {OpenWordReview} from './open-word-review.svelte';

  const {openWord, ready, canReview, lastMarked, left, onMark, onUndo}: {
    openWord: OpenWordReview;
    /** False while the next word is still loading */
    ready: boolean;
    canReview: boolean;
    lastMarked?: LastMarked;
    /** How many words are left to review, when the list shows only those */
    left?: number;
    onMark: () => Promise<void>;
    onUndo: (entryId: string) => Promise<void>;
  } = $props();

  const uid = $props.id();
  const historyService = useHistoryService();
  const viewService = useViewService();
  const writingSystemService = useWritingSystemService();

  const review = $derived(openWord.review);
  const author = $derived(review?.authorName && isolated(review.authorName));
  const date = $derived(formatDate(review?.reviewedAt, {dateStyle: 'medium', timeStyle: undefined}));
  const stateText = $derived.by(() => {
    if (review?.state === ReviewState.Reviewed) return author ? $t`Reviewed by ${author}, ${date}` : $t`Reviewed, ${date}`;
    if (review?.state === ReviewState.ChangedSince) return author ? $t`Changed since ${author} reviewed it on ${date}` : $t`Changed since it was reviewed on ${date}`;
    return $t`Not reviewed yet`;
  });
  const justMarked = $derived(!!lastMarked && lastMarked.id === review?.entryId && review.state === ReviewState.Reviewed && lastMarked.reviewedAt === review.reviewedAt);
  const wentOn = $derived(lastMarked && lastMarked.id !== review?.entryId ? lastMarked : undefined);

  let showChanges = $state(false);
  watch(() => review?.entryId, () => { showChanges = false; });
  const changes = resource(
    () => showChanges && review?.state === ReviewState.ChangedSince ? review : undefined,
    async shown => shown && {review: shown, commits: await historyService.changesSinceReview(shown.entryId)},
  );

  let buttons = $state<HTMLElement>();
  export function hasFocus(): boolean {
    return !!buttons?.contains(document.activeElement);
  }

  let undoing = $state(false);
  async function undo(entryId: string) {
    if (undoing) return;
    undoing = true;
    try {
      await onUndo(entryId);
    } finally {
      undoing = false;
    }
  }
</script>

<section class="mb-2 mx-2 md:ml-4 text-sm" aria-label={$t`Review`} data-testid="review-bar" bind:this={buttons}>
  <!-- Read out: only what an action or somebody else's change did, not the state of every word that is opened -->
  <div role="status">
    {#if justMarked}
      <span class="sr-only">{$t`Marked as reviewed`}</span>
      {#if left === 0}<p class="mb-1">{$t`Nothing left to review in this list.`}</p>{/if}
    {/if}
    {#if openWord.changedWhileOpen}
      <p class="mb-1 flex items-start gap-1.5 font-medium" data-testid="changed-while-open">
        <Icon icon="i-mdi-alert-circle-outline" class="size-4 shrink-0 mt-0.5" />
        {pt($t`This entry changed while it was open. Look at it again.`, $t`This word changed while it was open. Look at it again.`, viewService.currentView)}
      </p>
    {/if}
  </div>
  <div class="flex flex-wrap items-center gap-x-3 gap-y-1">
    <span class="flex items-center gap-1.5 text-muted-foreground" data-testid="review-state">
      {#if review?.state === ReviewState.Reviewed}
        <Icon icon="i-mdi-check-circle-outline" class="size-4 shrink-0" />
      {:else if review?.state === ReviewState.ChangedSince}
        <Icon icon="i-mdi-update" class="size-4 shrink-0 text-amber-700 dark:text-amber-400" />
      {/if}
      <span>{stateText}</span>
    </span>
    {#if review?.state === ReviewState.ChangedSince && historyService.loaded}
      <Button variant="ghost" size="xs" class="max-md:h-9" icon={showChanges ? 'i-mdi-chevron-up' : 'i-mdi-chevron-down'}
        aria-expanded={showChanges} aria-controls="{uid}-changes" onclick={() => showChanges = !showChanges}>
        {$t`What changed`}
      </Button>
    {/if}
    {#if canReview}
      <!-- One button for both, so the focus stays on it. aria-disabled for the same reason. -->
      {@const blocked = !ready || (justMarked ? undoing || !openWord.settled : !openWord.canMark)}
      {#if justMarked || review?.state !== ReviewState.Reviewed}
        <Button variant="outline" size="xs" class="max-md:h-9 aria-disabled:opacity-50" icon={justMarked ? 'i-mdi-undo' : 'i-mdi-check'}
          aria-disabled={blocked}
          onkeydown={event => { if (event.repeat && event.key === 'Enter') event.preventDefault(); }}
          onclick={() => { if (!blocked) void (justMarked ? undo(review!.entryId) : onMark()); }}>
          {justMarked ? $t`Undo` : $t`Mark reviewed`}
        </Button>
      {/if}
    {/if}
  </div>
  <!-- Under the button, which stays where it is: the next press there must not be Undo -->
  <div role="status">
    {#if wentOn}
      {@const headword = isolated(wentOn.headword)}
      <p class="mt-1 flex items-center gap-2 text-muted-foreground" data-testid="review-done">
        <Icon icon="i-mdi-check" class="size-4 shrink-0" />
        <span class="min-w-0 truncate">{$t`${headword} is reviewed`}</span>
        <Button variant="link" size="xs" class="px-1 max-md:h-9" aria-disabled={undoing} onclick={() => undo(wentOn.id)}>{$t`Undo`}</Button>
      </p>
    {/if}
  </div>
  {#if showChanges && review?.state === ReviewState.ChangedSince}
    <div id="{uid}-changes" class="mt-1 max-h-40 overflow-y-auto rounded-md border bg-muted/40 px-3 py-2" transition:slide={{duration: 100}} data-testid="changes-since">
      {#if changes.current}
        <ul class="space-y-2">
          {#each changes.current.commits as commit (commit.commitId)}
            {@const {entries, remaining} = summarizeActivity(commit.changes, commit.metadata, writingSystemService.wsIds)}
            <li>
              <p class="flex flex-wrap gap-x-2 text-xs text-muted-foreground">
                <AuthorLabel authorId={commit.metadata.authorId} authorName={commit.metadata.authorName} />
                <FormatDate date={commit.timestamp} />
              </p>
              {#each entries as {fact, info}, index (index)}
                <p><ChangeSummary {fact} {info} grouped /></p>
              {/each}
              <KeptAfterMergeNote metadata={commit.metadata} keptFrom={commit.changes.find(c => c.info.keptFrom)?.info.keptFrom} />
              {#if remaining > 0}<p class="text-muted-foreground">{$plural(remaining, {one: '(+# more change)', other: '(+# more changes)'})}</p>{/if}
            </li>
          {/each}
        </ul>
      {:else}
        <Icon icon="i-mdi-loading" class="size-4 animate-spin" />
      {/if}
    </div>
  {/if}
</section>
