<script lang="ts">
  import DictionaryEntry from '$lib/components/dictionary/DictionaryEntry.svelte';
  import HomographNumber from '$lib/components/dictionary/HomographNumber.svelte';
  import UnwrittenWord from '$lib/components/dictionary/UnwrittenWord.svelte';
  import {photoOf, recordingsOf, unwrittenKind} from '$lib/components/dictionary/unwritten-word';
  import {isNotFoundAudioId} from '$lib/components/audio/load-recording';
  import ListItem, {type ListItemProps} from '$lib/components/ListItem.svelte';
  import VariantBadge from '$lib/entry-editor/VariantBadge.svelte';
  import {isVariant, mainHeadwords} from '$lib/entry-editor/variant-links';
  import Badge from '$lib/components/ui/badge/badge.svelte';
  import type {IEntry, ReviewState} from '$lib/dotnet-types';
  import {showsField} from '$lib/views/view-data';
  import ReviewSign from '$project/review/ReviewSign.svelte';
  import {useCustomFieldService, usePartsOfSpeech, useWritingSystemService} from '$project/data';
  import type {WithoutChildrenOrChild} from 'bits-ui';
  import type {Snippet} from 'svelte';
  import {t} from 'svelte-i18n-lingui';
  import {useViewService} from '$lib/views/view-service.svelte';
  import {entityConfig} from '$lib/views/entity-config';
  import {pt, tvt} from '$lib/views/view-text';
  import {findEntryMatchLine, type MatchField} from './entry-match-line';
  import {findSearchMatchRanges} from '$lib/utils/search-highlight';
  import type {TextMatchOptions} from '$lib/utils/text-match';
  import type {Attachment} from 'svelte/attachments';
  import {directionFor} from '$lib/writing-system/text-direction';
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
    /** Given in gloss order: the row leads with the gloss of `senseId` in this writing system. */
    glossWs?: string;
    /** The sense that the row stands for, in gloss order. Undefined when the entry has none. */
    senseId?: string;
    /**
     * The search that found this entry. When the row shows no match itself (it matched in the gloss of a later
     * sense, another writing system, an example, ...), it adds one line with the text that matched.
     */
    searchMatch?: TextMatchOptions & {query: string};
    review?: ReviewState;
  };

  let {
    entry,
    ref = $bindable(null),
    badge,
    previewDictionary = false,
    sortWs,
    glossWs,
    senseId,
    searchMatch,
    review,
    ...rest
  }: Props = $props();

  const writingSystemService = useWritingSystemService();
  const partOfSpeechService = usePartsOfSpeech();
  const viewService = useViewService();
  const customFieldService = useCustomFieldService();
  const sensePreview = $derived(writingSystemService.viewFirstDefOrGlossIn(entry?.senses?.[0], viewService.currentView));

  const rowSense = $derived(glossWs === undefined ? undefined : entry?.senses.find(sense => sense.id === senseId));
  const shownSense = $derived(glossWs === undefined ? entry?.senses?.[0] : rowSense);
  const partOfSpeech = $derived(showsField(viewService.currentView, 'partOfSpeechId') ? shownSense?.partOfSpeech : undefined);
  /** Without a gloss in the sort's language, what else tells the sense apart: a gloss in another one, or the definition. */
  const rowGloss = $derived.by(() => {
    if (!rowSense || !glossWs) return undefined;
    if (rowSense.gloss[glossWs]) return {text: rowSense.gloss[glossWs], wsId: glossWs, ws: writingSystemService.getWritingSystem(glossWs, 'analysis')};
    const other = writingSystemService.firstIn(rowSense.gloss, writingSystemService.analysisNoAudio);
    if (other) return {text: other.value, wsId: other.ws.wsId, ws: other.ws, label: other.ws};
    const definition = writingSystemService.firstIn(rowSense.definition, writingSystemService.analysisNoAudio);
    return definition && {text: definition.value, wsId: definition.ws.wsId, ws: definition.ws};
  });

  const matchFieldLabels: Record<Exclude<MatchField, 'customField'>, string> = $derived({
    lexemeForm: pt($tvt(entityConfig.entry.lexemeForm.label), viewService.currentView),
    citationForm: pt($tvt(entityConfig.entry.citationForm.label), viewService.currentView),
    gloss: $t`Gloss`,
    definition: $t`Definition`,
    example: $t`Example`,
    translation: $t`Translation`,
    note: pt($tvt(entityConfig.entry.note.label), viewService.currentView),
  });
  // Whether the row shows a match is read off its rendered text, the way the highlighter finds matches.
  // So it holds for both list modes and any view, without repeating what they render. Undefined: not looked yet.
  let showsMatch = $state<boolean>();
  function watchShownMatch(element: Element): ReturnType<Attachment> {
    const query = searchMatch?.query.trim();
    if (!query) return;
    const options = {matchDiacritics: searchMatch?.matchDiacritics};
    function update() {
      showsMatch = findSearchMatchRanges(element, query!, options).some(range => !isCutOff(range));
    }
    update();
    const observer = new MutationObserver(update);
    observer.observe(element, {childList: true, subtree: true, characterData: true});
    return () => {
      observer.disconnect();
      showsMatch = undefined;
    };
  }
  /** Below the last line that a long text shows */
  function isCutOff(range: AbstractRange): boolean {
    const box = range.startContainer.parentElement?.closest('[data-clamped]');
    return !!box && range instanceof Range && range.getBoundingClientRect().top > box.getBoundingClientRect().bottom - 1;
  }
  const matchLine = $derived.by(() => {
    if (!entry || !searchMatch || showsMatch !== false) return undefined;
    // a row in gloss order stands for one sense, so another sense's match isn't its own
    const searched = glossWs === undefined ? entry : {...entry, senses: rowSense ? [rowSense] : []};
    const line = findEntryMatchLine(searched, {
      ...searchMatch,
      vernacular: writingSystemService.vernacularNoAudio.map(ws => ws.wsId),
      analysis: writingSystemService.analysisNoAudio.map(ws => ws.wsId),
      displayLexemeForm: wsId => writingSystemService.headword({...entry, citationForm: {}}, wsId),
      customFields: customFieldService.current,
    });
    if (!line) return undefined;
    const ws = [...writingSystemService.vernacularNoAudio, ...writingSystemService.analysisNoAudio].find(w => w.wsId === line.wsId);
    return {...line, ws, label: line.field === 'customField' ? line.customFieldLabel : matchFieldLabels[line.field], wsLabel: ws?.abbreviation || line.wsId};
  });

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
    if (previewDictionary && glossWs === undefined && !unwritten) return undefined; // shows a page of the dictionary
    const recording = features.audio ? recordingsOf(entry, writingSystemService.vernacular).find(uri => !isNotFoundAudioId(uri)) : undefined;
    // in gloss order a row stands for one sense
    const photo = photoOf(glossWs === undefined ? entry : {...entry, senses: rowSense ? [rowSense] : []});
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
  {:else}
    <!-- display: contents keeps the layout as it was. The match line stays outside, or it would count as shown. -->
    <div class="contents" {@attach watchShownMatch}>
      {#if glossWs !== undefined}
        <h2 class="font-medium text-2xl flex min-w-0 justify-between items-center gap-2">
          <span class="min-w-0 line-clamp-3 wrap-break-word" data-clamped>
            {#if rowGloss?.label}
              <span class="-mr-1 relative -bottom-px text-xs font-normal text-foreground/80" data-no-search-highlight title={rowGloss.label.name}>{rowGloss.label.abbreviation || rowGloss.label.wsId}</span>
            {/if}
            {#if rowGloss}
              <bdi lang={rowGloss.wsId} dir={directionFor(rowGloss.ws)} data-ws={rowGloss.wsId}>{rowGloss.text}</bdi>
            {:else}
              <span class="text-muted-foreground font-normal" data-no-search-highlight>{isVariant(entry) ? $t`Variant of ${mainHeadwords(entry)}` : $t`No gloss`}</span>
            {/if}
          </span>
          <VariantBadge {entry} />
        </h2>
        {@const headword = writingSystemService.viewBestHeadwordIn(entry, viewService.currentView, sortWs)}
        <div class="flex justify-between items-end gap-2">
          <div class="min-w-0 text-base wrap-break-word">
            {#if headword}<bdi lang={headword.ws.wsId} dir={directionFor(headword.ws)} data-ws={headword.ws.wsId}>{headword.value}<HomographNumber homographNumber={entry.homographNumber} /></bdi>{:else}<UnwrittenWord {entry} beside={!!media} fallback={$t`Untitled`} />{/if}
          </div>
          {#if partOfSpeech}
            <Badge data-no-search-highlight>
              {partOfSpeechService.getCurrentLabel(partOfSpeech)}
            </Badge>
          {/if}
        </div>
      {:else if previewDictionary}
        <!-- Clamped here and below: one word with a long text would fill the whole list -->
        <div class="line-clamp-6" data-clamped><DictionaryEntry {entry}/></div>
      {:else}
        <!-- Show the WS abbreviation if the headword we display does not match what the user is expecting -->
        {@const best = writingSystemService.viewBestHeadwordIn(entry, viewService.currentView, defaultWs)}
        {@const fallbackWs = best && best.ws.wsId !== defaultWs ? best.ws : undefined}
        <h2 class="font-medium text-2xl flex min-w-0 justify-between items-center gap-2">
          <span class="min-w-0 wrap-break-word">
            {#if fallbackWs}
              <span class="-mr-1 relative -bottom-px text-xs font-normal text-foreground/80" data-no-search-highlight title={fallbackWs.name}>{fallbackWs.abbreviation || fallbackWs.wsId}</span>
            {/if}
            {#if best?.value}<span lang={best.ws.wsId} dir={directionFor(best.ws)} data-ws={best.ws.wsId}>{best.value}<HomographNumber homographNumber={entry.homographNumber} /></span>{:else}<UnwrittenWord {entry} beside={!!media} fallback={$t`Untitled`} />{/if}
          </span>
          <span class="flex shrink-0 items-center gap-1">
            <VariantBadge {entry} />
            {@render badge?.()}
          </span>
          <ReviewSign state={review} />
        </h2>
        {#if entry.senses.length || isVariant(entry)}
          <div class="flex justify-between items-end gap-2">
            {#if !sensePreview && isVariant(entry)}
              <!-- Usually has no meaning of its own, or an empty one, so the row would look like an empty entry -->
              <div class="min-w-0 text-sm text-muted-foreground wrap-break-word" data-no-search-highlight>{$t`Variant of ${mainHeadwords(entry)}`}</div>
            {:else}
              <div class="min-w-0 text-start text-sm text-muted-foreground line-clamp-3 wrap-break-word" data-clamped lang={sensePreview?.ws.wsId} dir={directionFor(sensePreview?.ws)} data-ws={sensePreview?.ws.wsId}>
                {sensePreview?.value}
              </div>
            {/if}
            {#if partOfSpeech}
              <Badge data-no-search-highlight>
                {partOfSpeechService.getCurrentLabel(partOfSpeech)}
              </Badge>
            {/if}
          </div>
        {/if}
      {/if}
    </div>
    {#if matchLine}
      <!-- The label is inline and the text flows on from it, so the text wraps to the full width of the row. -->
      <div class="mt-1 text-sm line-clamp-2 wrap-break-word" data-testid="match-line">
        <span class="me-1 text-xs text-muted-foreground" data-no-search-highlight>{matchLine.label} · {matchLine.wsLabel}</span>
        <!-- isolated, so right-to-left text keeps its order next to the label -->
        <bdi lang={matchLine.wsId} dir={directionFor(matchLine.ws)} data-ws={matchLine.wsId}>{matchLine.text}</bdi>
      </div>
    {/if}
  {/if}
</ListItem>
