<script lang="ts">
  import {Icon} from '$lib/components/ui/icon';
  import {ReviewState} from '$lib/dotnet-types';
  import {t} from 'svelte-i18n-lingui';

  const {state}: {state?: ReviewState} = $props();
</script>

<!-- Nothing for a word that nobody reviewed: at first that is nearly every row. -->
{#if state === ReviewState.Reviewed}
  <span class="shrink-0 inline-flex text-muted-foreground" title={$t`Reviewed`} data-no-search-highlight data-testid="review-sign">
    <Icon icon="i-mdi-check-circle-outline" class="size-4" />
    <span class="sr-only">{$t`Reviewed`}</span>
  </span>
{:else if state === ReviewState.ChangedSince}
  <span class="shrink-0 inline-flex text-amber-700 dark:text-amber-400" title={$t`Changed since it was reviewed`} data-no-search-highlight data-testid="review-sign">
    <Icon icon="i-mdi-update" class="size-4" />
    <span class="sr-only">{$t`Changed since it was reviewed`}</span>
  </span>
{/if}
