<script lang="ts" module>
  import type {SubjectSummary} from './entry-comment-summary.svelte';

  /** What an editor needs to offer comments on a meaning or example. */
  export type SubjectComments = {
    /** People with something to read see the button without it too. */
    canStart: boolean;
    of: (subjectId: string) => SubjectSummary;
    show: (subjectId: string) => void;
  };
</script>

<script lang="ts">
  import {Button} from '$lib/components/ui/button';
  import {useViewService} from '$lib/views/view-service.svelte';
  import {pt} from '$lib/views/view-text';
  import {plural, t} from 'svelte-i18n-lingui';

  let {comments, subjectId, type, number}: {
    comments: SubjectComments;
    subjectId: string;
    type: 'sense' | 'example';
    /** As shown in the header. */
    number: number | string;
  } = $props();

  const viewService = useViewService();
  const summary = $derived(comments.of(subjectId));
  const name = $derived.by(() => {
    if (!summary.total) return type === 'sense'
      ? pt($t`Comment on sense ${number}`, $t`Comment on meaning ${number}`, viewService.currentView)
      : $t`Comment on example ${number}`;
    return [
      type === 'sense'
        ? pt($t`Comments on sense ${number}`, $t`Comments on meaning ${number}`, viewService.currentView)
        : $t`Comments on example ${number}`,
      summary.open && $plural(summary.open, {one: '# open conversation', other: '# open conversations'}),
      summary.unread && $plural(summary.unread, {one: '# unread comment', other: '# unread comments'}),
    ].filter(Boolean).join(', ');
  });
</script>

{#if comments.canStart || summary.total}
  <div class="relative">
    <Button
      size="icon"
      variant="secondary"
      icon={summary.total ? 'i-mdi-comment-text' : 'i-mdi-comment-text-outline'}
      title={name}
      aria-label={name}
      onclick={() => comments.show(subjectId)}
    />
    {#if summary.open || summary.unread}
      <span
        aria-hidden="true"
        class={[
          'pointer-events-none absolute -top-1 -end-1 flex h-4 min-w-4 items-center justify-center rounded-full px-1 text-[10px] leading-none ring-2 ring-background',
          summary.unread ? 'bg-primary text-primary-foreground' : 'bg-muted-foreground text-background',
        ]}
      >
        {summary.open || ''}
      </span>
    {/if}
  </div>
{/if}
