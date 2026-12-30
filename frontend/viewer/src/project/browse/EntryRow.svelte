<script lang="ts">
  import DictionaryEntry from '$lib/components/dictionary/DictionaryEntry.svelte';
  import HomographNumber from '$lib/components/dictionary/HomographNumber.svelte';
  import UnwrittenWord from '$lib/components/dictionary/UnwrittenWord.svelte';
  import {photoOf, recordingsOf, unwrittenKind} from '$lib/components/dictionary/unwritten-word';
  import {isNotFoundAudioId} from '$lib/components/audio/load-recording';
  import ListItem, {type ListItemProps} from '$lib/components/ListItem.svelte';
  import Badge from '$lib/components/ui/badge/badge.svelte';
  import type {IEntry} from '$lib/dotnet-types';
  import {usePartsOfSpeech, useWritingSystemService} from '$project/data';
  import type {WithoutChildrenOrChild} from 'bits-ui';
  import type {Snippet} from 'svelte';
  import {t} from 'svelte-i18n-lingui';
  import {useViewService} from '$lib/views/view-service.svelte';
  import {useFeatures} from '$lib/services/feature-service';
  import RowPhoto from './row-media/RowPhoto.svelte';
  import RowPlayButton from './row-media/RowPlayButton.svelte';
  import {useRowPlayer} from './row-media/row-player.svelte';

  interface Props extends WithoutChildrenOrChild<ListItemProps> {
    entry?: IEntry;
    badge?: Snippet;
    previewDictionary?: boolean;
    /** Writing system being sorted by; the shown headword prefers it. Undefined = default vernacular. */
    sortWs?: string;
  };

  let {
    entry,
    ref = $bindable(null),
    badge,
    previewDictionary = false,
    sortWs,
    ...rest
  }: Props = $props();

  const writingSystemService = useWritingSystemService();
  const partOfSpeechService = usePartsOfSpeech();
  const viewService = useViewService();
  const sensePreview = $derived(writingSystemService.viewFirstDefOrGlossVal(entry?.senses?.[0], viewService.currentView));
  const partOfSpeech = $derived(entry?.senses?.[0]?.partOfSpeech);

  const defaultWs = $derived(sortWs
    ?? writingSystemService.viewVernacularNoAudio(viewService.currentView)[0]?.wsId
    ?? '');

  const features = useFeatures();
  const player = useRowPlayer();
  /** For everybody who finds a word by its photo or sound, also after somebody else has written it down */
  const media = $derived.by(() => {
    if (!entry) return undefined;
    const unwritten = !!unwrittenKind(entry, writingSystemService.vernacular)
      && !writingSystemService.viewBestHeadwordIn(entry, viewService.currentView, defaultWs);
    if (previewDictionary && !unwritten) return undefined; // shows a page of the dictionary
    const recording = features.audio ? recordingsOf(entry, writingSystemService.vernacular).find(uri => !isNotFoundAudioId(uri)) : undefined;
    const photo = photoOf(entry);
    return photo || recording ? {photo, recording, unwritten} : undefined;
  });

  const word = $derived(
    (entry && writingSystemService.viewBestHeadwordIn(entry, viewService.currentView, defaultWs)?.value) || $t`Recorded word`,
  );
  function onclick(...args: Parameters<NonNullable<ListItemProps['onclick']>>) {
    player.stop();
    rest.onclick?.(...args);
  }

  // Generate random widths for skeleton UI elements
  function randomWidth(min: number, max: number): string {
    const percentage = Math.floor(Math.random() * (max - min + 1) + min);
    return `${percentage}%`;
  }

  // Generate random values when component is created
  const headwordWidth = randomWidth(20, 50);
  const definitionWidth = randomWidth(10, 70);

  // Calculate animation delay based on index (staggered effect)
  const animationDelay = `${(Math.random() * 5) * 0.15}s`;
</script>

{#snippet mediaOfRow()}
  {#if media}
    <span class="-ms-2 flex shrink-0 items-center gap-1">
      {#if media.photo}
        <RowPhoto mediaUri={media.photo} placeholder={media.unwritten} opened={rest.selected} />
      {/if}
      {#if media.recording}<span class="w-9"></span>{/if}
    </span>
  {/if}
{/snippet}

{#snippet playButton()}
  {#if media?.recording}
    <RowPlayButton mediaUri={media.recording} {word} row={ref} />
  {/if}
{/snippet}

<ListItem bind:ref {...rest} {onclick} actions={media && mediaOfRow} beside={media?.recording ? playButton : undefined}>
  {#if rest.skeleton || !entry}
    <div class="h-8 flex items-center">
      <div class="h-5 motion-safe:animate-shimmer rounded" style="width: {headwordWidth}"></div>
    </div>
    <div class="flex justify-between items-end gap-2">
      <div class="h-4 my-0.5 motion-safe:animate-pulse bg-muted-foreground/20 rounded" style="width: {definitionWidth}; animation-delay: {animationDelay}"></div>
      <div class="h-5.5 w-12 shrink-0 motion-safe:animate-pulse bg-muted-foreground/20 rounded-full" style="animation-delay: {animationDelay}"></div>
    </div>
  {:else if previewDictionary}
    <DictionaryEntry {entry}/>
  {:else}
    <!-- Show the WS abbreviation if the headword we display does not match what the user is expecting -->
    {@const best = writingSystemService.viewBestHeadwordIn(entry, viewService.currentView, defaultWs)}
    {@const fallbackWs = best && best.ws.wsId !== defaultWs ? best.ws : undefined}
    <h2 class="font-medium text-2xl flex min-w-0 justify-between items-center gap-2">
      <span class="min-w-0 wrap-break-word">
        {#if fallbackWs}
          <span class="-mr-1 relative -bottom-px text-xs font-normal text-foreground/80" data-no-search-highlight title={fallbackWs.name}>{fallbackWs.abbreviation || fallbackWs.wsId}</span>
        {/if}
        {#if best?.value}{best.value}<HomographNumber homographNumber={entry.homographNumber} />{:else}<UnwrittenWord {entry} beside={!!media} fallback={$t`Untitled`} />{/if}
      </span>
      {@render badge?.()}
    </h2>
    {#if entry.senses.length}
      <div class="flex justify-between items-end">
        <div class="text-sm text-muted-foreground">
          {sensePreview}
        </div>
        {#if partOfSpeech}
          <Badge data-no-search-highlight>
            {partOfSpeechService.getLabel(partOfSpeech)}
          </Badge>
        {/if}
      </div>
    {/if}
  {/if}
</ListItem>
