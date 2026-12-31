<script lang="ts">
  import type {IActivityEntryName} from '$lib/dotnet-types/generated-types/LcmCrdt/IActivityEntryName';
  import type {ICommitMetadata} from '$lib/dotnet-types/generated-types/SIL/Harmony/Core/ICommitMetadata';
  import {TAKEN_ALONG_KEY} from '$lib/activity/utils';
  import {homographSubscript} from '$lib/components/dictionary/homograph-subscript';
  import {Icon} from '$lib/components/ui/icon';
  import {t} from 'svelte-i18n-lingui';

  interface Props {
    metadata: ICommitMetadata;
    /** The word that was merged, if it is known which one */
    keptFrom?: IActivityEntryName;
  }
  const {metadata, keptFrom}: Props = $props();
  const headword = $derived(keptFrom?.headword && keptFrom.headword + homographSubscript(keptFrom.homographNumber));
</script>

{#if metadata.extraMetadata[TAKEN_ALONG_KEY]}
  <span class="flex items-center gap-1 text-sm" data-testid="kept-after-merge">
    <Icon icon="i-mdi-call-merge" class="size-4 shrink-0" />
    <!-- The author's app did this, not the author -->
    <span class="min-w-0 wrap-break-word">{headword ? $t`Text kept automatically after merging “${headword}”` : $t`Text kept automatically after a merge`}</span>
  </span>
{/if}
