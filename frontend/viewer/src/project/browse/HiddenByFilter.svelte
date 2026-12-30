<script lang="ts">
  import {t} from 'svelte-i18n-lingui';
  import {formatNumber} from '$lib/components/ui/format';

  let {hiddenCount, filtersActive, onClearFilters, onShowAll}: {
    /** How many more entries the list would have without any filter. */
    hiddenCount: number;
    /** False when only the view's own choice of morph types hides them. */
    filtersActive: boolean;
    onClearFilters: () => void;
    onShowAll: () => void;
  } = $props();

  const amount = $derived(formatNumber(hiddenCount));
</script>

<!-- What hides them and the way out are separate: pressing a number that also clears would be a surprise. -->
<span>{filtersActive ? $t`${amount} hidden by filters.` : $t`${amount} hidden by this view.`}</span>
<button type="button" class="underline hover:text-foreground max-md:py-1.5" onclick={filtersActive ? onClearFilters : onShowAll}>
  {filtersActive ? $t`Clear filters` : $t`Show all`}
</button>
