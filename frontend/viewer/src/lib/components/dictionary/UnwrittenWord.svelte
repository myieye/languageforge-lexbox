<script lang="ts">
  import {Icon} from '$lib/components/ui/icon';
  import type {IEntry} from '$lib/dotnet-types';
  import {useWritingSystemService} from '$project/data';
  import {t} from 'svelte-i18n-lingui';
  import type {ReadonlyDeep} from 'type-fest';
  import {unwrittenKind} from './unwritten-word';

  /** Names a word that nobody has written down yet */
  const {
    entry,
    fallback,
    beside = false,
  }: {
    entry: ReadonlyDeep<IEntry>;
    fallback?: string;
    /** The photo or the recording itself is beside it, so it needs no sign */
    beside?: boolean;
  } = $props();

  const writingSystemService = useWritingSystemService();
  const kind = $derived(unwrittenKind(entry, writingSystemService.vernacular));
</script>

{#if kind}
  <span class={['text-muted-foreground', beside && 'text-base font-normal']} data-no-search-highlight>
    {#if !beside}<Icon
        icon={kind === 'recording' ? 'i-mdi-volume-high' : 'i-mdi-image'}
        class="size-5 align-[-0.15em]"
      />{/if}
    {kind === 'recording' ? $t`Recorded word` : $t`Photo without a word`}
  </span>
{:else if fallback}
  <span data-no-search-highlight>{fallback}</span>
{/if}
