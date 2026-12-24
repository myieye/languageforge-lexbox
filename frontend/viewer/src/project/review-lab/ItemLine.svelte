<script lang="ts">
  import Badge from '$lib/components/ui/badge/badge.svelte';
  import {FormatRelativeDate} from '$lib/components/ui/format';
  import {itemLabel, reviewLab, type LabItem} from './review-lab.svelte';

  const {item, showStatus = false}: {item: LabItem; showStatus?: boolean} = $props();
  const status = {waiting: 'Waiting for review', approved: 'Approved', declined: 'Declined', reviewed: 'Reviewed'};
</script>

<span class="flex flex-wrap items-center gap-x-2 gap-y-1 text-xs text-muted-foreground" data-no-search-highlight>
  <Badge variant="outline" class={item.status === 'waiting' && item.kind === 'suggestion' ? 'border-dashed' : ''}>
    {showStatus ? status[item.status] : itemLabel(item)}
  </Badge>
  {#if item.author !== reviewLab.me}<span>{item.author}</span>{/if}
  <FormatRelativeDate date={item.date} maxUnits={1} />
</span>
