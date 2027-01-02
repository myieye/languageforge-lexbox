<script lang="ts">
  import AudioInput from '$lib/components/field-editors/audio-input.svelte';
  import {recordingsOf} from '$lib/components/dictionary/unwritten-word';
  import type {IEntryOutline} from '$lib/dotnet-types';
  import {firstTruthy} from '$lib/utils';
  import {useWritingSystemService} from '$project/data';
  import {t} from 'svelte-i18n-lingui';

  /** What the dictionary has for the current line of a word list */
  const {entries}: {entries: IEntryOutline[]} = $props();
  const writingSystems = useWritingSystemService();
</script>

{#if entries.length}
  <ul class="flex flex-wrap justify-center gap-2 pt-1" aria-label={$t`Already in the dictionary`} data-testid="existing-words">
    {#each entries as entry (entry.id)}
      {@const headword = firstTruthy(writingSystems.vernacularNoAudio, ({wsId}) => writingSystems.headword(entry, wsId))}
      <li class="bg-muted flex min-h-12 items-center gap-1 rounded-lg px-3 text-lg">
        {#if headword}<span dir="auto">{headword}</span>{/if}
        {#each recordingsOf({...entry, senses: []}, writingSystems.vernacular) as audioId (audioId)}
          <AudioInput {audioId} readonly />
        {:else}
          {#if !headword}<span class="text-muted-foreground">{$t`Photo without a word`}</span>{/if}
        {/each}
      </li>
    {/each}
  </ul>
{/if}
