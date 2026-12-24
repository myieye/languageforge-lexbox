<script lang="ts">
  import {Icon} from '$lib/components/ui/icon';
  import {Toggle} from '$lib/components/ui/toggle';
  import * as Tooltip from '$lib/components/ui/tooltip';
  import {plural} from 'svelte-i18n-lingui';

  let {
    count,
    unreadComments = $bindable(false)
  }: { count: number, unreadComments: boolean } = $props();

  const label = $derived($plural(count, {one: '# unread comment', other: '# unread comments'}));
</script>

{#if count > 0 || unreadComments}
  <Tooltip.Root>
    <Tooltip.Trigger>
      {#snippet child({props})}
        <Toggle
          {...props}
          bind:pressed={unreadComments}
          variant="outline"
          size="sm"
          aria-label={label}
          class="h-7 min-w-0 gap-1 rounded-full px-2 text-xs text-muted-foreground
                 data-[state=on]:border-primary data-[state=on]:bg-primary/10 data-[state=on]:text-primary
                 data-[state=on]:hover:bg-primary/15 data-[state=on]:hover:text-primary"
        >
          <Icon icon={unreadComments ? 'i-mdi-comment-text' : 'i-mdi-comment-text-outline'} class="size-3.5" />
          {count}
        </Toggle>
      {/snippet}
    </Tooltip.Trigger>
    <Tooltip.Content>{label}</Tooltip.Content>
  </Tooltip.Root>
{/if}
