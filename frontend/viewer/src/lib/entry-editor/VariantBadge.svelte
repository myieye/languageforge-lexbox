<script lang="ts">
  import {Badge} from '$lib/components/ui/badge';
  import type {IEntry} from '$lib/dotnet-types';
  import {t} from 'svelte-i18n-lingui';
  import type {ReadonlyDeep} from 'type-fest';
  import {isVariant, mainHeadwords} from './variant-links';

  // Independent of the view: a variant that isn't marked looks like a duplicate or a mistake
  const {entry}: {entry: ReadonlyDeep<IEntry>} = $props();
</script>

{#if isVariant(entry)}
  <Badge variant="outline" data-testid="variant-badge" data-no-search-highlight title={$t`Variant of ${mainHeadwords(entry)}`}>
    {$t`Variant`}
  </Badge>
{/if}
