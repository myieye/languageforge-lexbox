<script lang="ts">
  import type {IEntry} from '$lib/dotnet-types';
  import {useVariantTypeNames} from '$project/data';
  import {entryBrowseParams} from '$lib/utils/search-params';
  import {cn} from '$lib/utils';
  import {T} from 'svelte-i18n-lingui';
  import {Link} from 'svelte-routing';
  import type {ReadonlyDeep} from 'type-fest';
  import {mainEntries} from './variant-links';

  // Independent of the view, like VariantBadge
  const {entry, class: className}: {entry: ReadonlyDeep<IEntry>; class?: string} = $props();

  const variantTypeNames = useVariantTypeNames();
  const mains = $derived(mainEntries(entry, variantTypeNames));
</script>

{#if mains.length}
  <p class={cn('text-sm text-muted-foreground wrap-break-word', className)} data-testid="variant-of-line">
    <T msg="Variant of #">
      {#each mains as {id, headword, types}, i (id)}
        {i ? '; ' : ''}<Link class="underline hover:text-foreground" to="browse?{entryBrowseParams(id)}"><bdi>{headword}</bdi></Link>{types ? ` (${types})` : ''}
      {/each}
    </T>
  </p>
{/if}
