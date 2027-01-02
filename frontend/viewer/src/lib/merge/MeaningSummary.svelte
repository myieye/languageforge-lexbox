<script lang="ts">
  import type {ISense} from '$lib/dotnet-types';
  import {Badge} from '$lib/components/ui/badge';
  import {hasSentence} from '$lib/utils/example-sentence';
  import {asString, usePartsOfSpeech, useWritingSystemService} from '$project/data';
  import {plural, t} from 'svelte-i18n-lingui';
  import {useMergeLabels} from './merge-labels';
  import {directionFor} from '$lib/writing-system/text-direction';

  /** Everything that tells one meaning from another, whatever the current view hides. */
  const {sense}: {sense: ISense} = $props();

  const writingSystemService = useWritingSystemService();
  const partsOfSpeech = usePartsOfSpeech();
  const partOfSpeech = $derived(partsOfSpeech.current.find(pos => pos.id === sense.partOfSpeechId)?.label);
  const texts = $derived(writingSystemService.analysisNoAudio
    .map(ws => ({ws, gloss: sense.gloss[ws.wsId], definition: asString(sense.definition[ws.wsId])}))
    .filter(({gloss, definition}) => gloss || definition));
  const labels = useMergeLabels();
  const customTexts = $derived(labels.customTexts(sense));
  const exampleCount = $derived(sense.exampleSentences.filter(hasSentence).length);
  const pictureCount = $derived(sense.pictures?.length ?? 0);
</script>

<div class="min-w-0 space-y-1 text-sm">
  {#if partOfSpeech}<p class="italic text-muted-foreground">{partOfSpeech}</p>{/if}
  {#each texts as {ws, gloss, definition} (ws.wsId)}
    <p class="wrap-anywhere">
      <span class="text-xs text-muted-foreground">{ws.abbreviation}</span>
      {#if gloss}<span class="font-medium" lang={ws.wsId} dir={directionFor(ws)} data-ws={ws.wsId}>{gloss}</span>{/if}{#if gloss && definition}:{/if}
      {#if definition}<span lang={ws.wsId} dir={directionFor(ws)} data-ws={ws.wsId}>{definition}</span>{/if}
    </p>
  {:else}
    <p class="text-muted-foreground">{$t`No gloss or definition`}</p>
  {/each}
  {#each customTexts as {field, customFieldId, wsId, text} (`${customFieldId}|${wsId}`)}
    <p class="wrap-anywhere"><span class="text-xs text-muted-foreground">{labels.field({field, customFieldId})}</span> <span lang={wsId} dir={labels.direction(wsId)} data-ws={wsId}>{text}</span></p>
  {/each}
  {#if sense.semanticDomains.length || exampleCount || pictureCount}
    <p class="flex flex-wrap items-center gap-1.5 pt-0.5 text-xs text-muted-foreground">
      {#each sense.semanticDomains as domain (domain.id)}
        <Badge variant="outline" class="max-w-full font-normal"><span class="truncate">{domain.code} {writingSystemService.pickBestAlternative(domain.name, 'analysis')}</span></Badge>
      {/each}
      {#if exampleCount}<span>{$plural(exampleCount, {one: '# example', other: '# examples'})}</span>{/if}
      {#if pictureCount}<span>{$plural(pictureCount, {one: '# picture', other: '# pictures'})}</span>{/if}
    </p>
  {/if}
</div>
