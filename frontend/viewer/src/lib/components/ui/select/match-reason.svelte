<script lang="ts">
  import {highlightSearchMatches} from '$lib/utils/search-highlight';

  let {reason, filter}: {reason?: string; filter: string} = $props();
</script>

{#if reason}
  <span class="block text-xs text-muted-foreground" {@attach highlightSearchMatches(filter)}>
    <bdi>{reason}</bdi>
  </span>
{/if}
