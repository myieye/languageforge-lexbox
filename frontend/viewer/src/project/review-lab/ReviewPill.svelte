<script lang="ts">
  import {Button} from '$lib/components/ui/button';
  import {Icon} from '$lib/components/ui/icon';
  import {Toggle} from '$lib/components/ui/toggle';
  import * as Select from '$lib/components/ui/select';
  import {reviewLab} from './review-lab.svelte';
  import ReviewSettings from './ReviewSettings.svelte';

  let {filter = $bindable()}: {filter: string | undefined} = $props();

  const count = $derived(reviewLab.isManager
    ? reviewLab.waiting.length
    : reviewLab.mine.length);
  const label = $derived(reviewLab.isManager ? `${count} to review` : `${count} suggested by me`);
  const authors = $derived([...new Set(reviewLab.waiting.map(i => i.author))]);
  let settingsOpen = $state(false);
</script>

{#if (reviewLab.isManager || reviewLab.needsApproval) && (count || filter !== undefined)}
  <Toggle
    pressed={filter !== undefined}
    onPressedChange={(on) => filter = on ? '' : undefined}
    variant="outline"
    size="sm"
    class="h-8 shrink-0 gap-1 rounded-full px-2 text-xs text-muted-foreground
           data-[state=on]:border-primary data-[state=on]:bg-primary/10 data-[state=on]:text-primary"
  >
    <Icon icon="i-mdi-check-circle-outline" class="size-3.5" />
    {label}
  </Toggle>
{/if}
{#if reviewLab.isManager && filter !== undefined}
  <Select.Root type="single" bind:value={() => filter || 'all', (v) => filter = v === 'all' ? '' : v}>
    <Select.Trigger size="sm" class="w-auto gap-1 text-xs" aria-label="Changed by">{filter ? `By ${filter}` : 'By anyone'}</Select.Trigger>
    <Select.Content>
      <Select.Item value="all" label="By anyone">By anyone</Select.Item>
      {#each authors as author (author)}
        <Select.Item value={author} label={author}>{author} ({reviewLab.waiting.filter(i => i.author === author).length})</Select.Item>
      {/each}
    </Select.Content>
  </Select.Root>
{/if}
{#if reviewLab.isManager}
  <Button variant="ghost" size="icon-xs" icon="i-mdi-cog" aria-label="Review settings" onclick={() => settingsOpen = true} />
  <ReviewSettings bind:open={settingsOpen} />
{/if}
