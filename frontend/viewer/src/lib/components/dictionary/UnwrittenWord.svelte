<script lang="ts">
  import {Icon} from '$lib/components/ui/icon';
  import type {IEntry} from '$lib/dotnet-types';
  import {useWritingSystemService} from '$project/data';
  import {t} from 'svelte-i18n-lingui';
  import type {ReadonlyDeep} from 'type-fest';
  import {unwrittenKind} from './unwritten-word';

  /** Names a word that nobody has written down yet */
  const {entry, fallback}: {entry: ReadonlyDeep<IEntry>; fallback?: string} = $props();

  const writingSystemService = useWritingSystemService();
  const kind = $derived(unwrittenKind(entry, writingSystemService.vernacular));
</script>

{#if kind}
  <span class="text-muted-foreground" data-no-search-highlight>
    <Icon icon={kind === 'recording' ? 'i-mdi-volume-high' : 'i-mdi-image'} class="size-5 align-[-0.15em]" />
    {kind === 'recording' ? $t`Recorded word` : $t`Photo without a word`}
  </span>
{:else if fallback}
  <span data-no-search-highlight>{fallback}</span>
{/if}
