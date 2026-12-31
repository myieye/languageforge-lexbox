<script lang="ts">
  import type {IEntry, ISemanticDomain, ISense} from '$lib/dotnet-types';
  import {
    usePartsOfSpeech,
    useSemanticDomains,
    asString,
    useVariantTypeNames,
    useWritingSystemService,
  } from '$project/data';
  import type {HTMLAttributes} from 'svelte/elements';
  import {Icon} from '$lib/components/ui/icon';
  import {cn} from '$lib/utils';
  import {untrack, type Snippet} from 'svelte';
  import Headwords from './Headwords.svelte';
  import {directionFor} from '$lib/writing-system/text-direction';
  import {useViewService} from '$lib/views/view-service.svelte';
  import {senseNumbers} from '$lib/entry-editor/sense-numbers';
  import {mainEntries} from '$lib/entry-editor/variant-links';
  import {showsField} from '$lib/views/view-data';
  import type {FieldId} from '$lib/views/entity-config';
  import {t} from 'svelte-i18n-lingui';
  let {
    entry,
    showLinks = false,
    lines = $bindable(),
    actions,
    class: className,
    headwordClass = '',
    highlightSenseId = undefined,
    highlightExampleId = undefined,
    hideExamples = false,
    showSemanticDomains = false,
    inline = false,
    respectView = true,
    ...restProps
  }: HTMLAttributes<HTMLDivElement> & {
    entry: IEntry;
    showLinks?: boolean;
    lines?: number;
    actions?: Snippet;
    headwordClass?: string;
    highlightSenseId?: string;
    highlightExampleId?: string;
    hideExamples?: boolean;
    /** For where the preview is the word itself. In lists and pickers they would be clutter. */
    showSemanticDomains?: boolean;
    /** Render senses as one flowing line (no line break per sense) — for compact previews */
    inline?: boolean;
    /** false shows every field and writing system, not just the current view's */
    respectView?: boolean;
  } = $props();

  $effect(() => {
    lines = numbered ? senses.length + 1 : 1;
  });

  const wsService = useWritingSystemService();
  const viewService = useViewService();
  const variantTypeNames = useVariantTypeNames();

  const variantOf = $derived(
    mainEntries(entry, variantTypeNames)
      .map(({headword, types}) => (types ? `${headword} (${types})` : headword))
      .join('; '),
  );

  // A meaning keeps its number when the view hides another one
  const numbers = $derived(senseNumbers(entry.senses));
  function shows(fieldId: FieldId, inView = respectView): boolean {
    return !inView || showsField(viewService.currentView, fieldId);
  }
  const showSenses = $derived(
    (['partOfSpeechId', 'gloss', 'definition', 'sentence', 'translations'] as const).some((field) => shows(field)) ||
      (showSemanticDomains && shows('semanticDomains')),
  );

  const numbered = $derived(entry.senses.length > 1);
  const senses = $derived(
    showSenses
      ? entry.senses
          .map((sense, i) => ({...getRenderedContent(sense), number: numbers[i], position: i + 1}))
          // Leave out what the view hides, but not a meaning that is empty in every view
          .filter((rendered, i) => !isBlank(rendered) || isBlank(getRenderedContent(entry.senses[i], false)))
      : [],
  );

  function isBlank({
    partOfSpeech,
    glossesAndDefs,
    exampleSentences,
    semanticDomains,
  }: ReturnType<typeof getRenderedContent>): boolean {
    return (
      !partOfSpeech &&
      !glossesAndDefs.length &&
      !exampleSentences.some(({sentences}) => sentences.length) &&
      !semanticDomains.length
    );
  }

  /**
   * Returns the rendered content for a sense.
   * Primary purpose is to filter out list items that won't be rendered,
   * so we can easily/reliably determine if an item is the last that will be rendered.
   * @param sense
   * @param inView false gives what a view that shows everything would render
   */
  function getRenderedContent(sense: ISense, inView = respectView) {
    const view = viewService.currentView;
    const vernacularWs = inView ? wsService.viewVernacularNoAudio(view) : wsService.vernacularNoAudio;
    const analysisWs = (inView ? wsService.viewAnalysis(view) : wsService.analysis).filter((ws) => !ws.isAudio);
    return {
      id: sense.id,
      partOfSpeech:
        shows('partOfSpeechId', inView) && partsOfSpeech.current.find((pos) => pos.id === sense.partOfSpeechId)?.label,
      glossesAndDefs: analysisWs
        .map((ws) => ({
          wsId: ws.wsId,
          wsAbbr: ws.abbreviation,
          dir: directionFor(ws),
          gloss: shows('gloss', inView) && sense.gloss[ws.wsId],
          definition: shows('definition', inView) && asString(sense.definition[ws.wsId]),
          color: wsService.wsColor(ws.wsId, 'analysis'),
        }))
        .filter(({gloss, definition}) => gloss || definition),
      exampleSentences: sense.exampleSentences.map((example) => ({
        id: example.id,
        sentences: [
          ...vernacularWs.map((ws) => ({
            wsId: ws.wsId,
            dir: directionFor(ws),
            text: shows('sentence', inView) && asString(example.sentence[ws.wsId]),
            color: wsService.wsColor(ws.wsId, 'vernacular'),
          })),
          ...analysisWs.map((ws) => ({
            wsId: ws.wsId,
            dir: directionFor(ws),
            text: shows('translations', inView) && asString(example.translations[0]?.text?.[ws.wsId]),
            color: wsService.wsColor(ws.wsId, 'analysis'),
          })),
        ].filter(({text}) => !!text),
      })),
      semanticDomains:
        showSemanticDomains && shows('semanticDomains', inView)
          ? sense.semanticDomains.map(currentDomain).map(({id, code, name}) => ({
              id,
              label: [code, wsService.pickBestAlternative(name, 'analysis')].filter(Boolean).join(' - '),
            }))
          : [],
    };
  }

  const partsOfSpeech = usePartsOfSpeech();
  const allDomains = untrack(() => showSemanticDomains) ? useSemanticDomains() : undefined;
  const domainsById = $derived(new Map(allDomains?.current.map((domain) => [domain.id, domain])));

  /** A meaning keeps its own copy, which stays as it was when the domain is renamed */
  function currentDomain(copy: ISemanticDomain): ISemanticDomain {
    return domainsById.get(copy.id) ?? copy;
  }
</script>

<!-- Texts end with a space of their own: Chromium leaves out the one between two elements when it names a row by its texts. -->
{#snippet senseNumber({number, position}: {number: string; position: number})}
  {#if showLinks}
    <!-- eslint-disable-next-line svelte/no-navigation-without-resolve -->
    <a href={`${location.href.replace(location.hash, '')}#sense${position}`} class="font-bold group/sense underline">
      <Icon
        icon="i-mdi-link"
        class={cn(
          'opacity-0',
          'group-hover/sense:opacity-100 group-hover/sense:visible transition-all',
          'size-4 align-sub',
        )}
      /><span class="ml-[2px]" data-no-search-highlight>{number}</span>
    </a>
  {:else}
    <span class="font-bold" data-no-search-highlight>{number}</span>
  {/if}
  <!-- eslint-disable-next-line svelte/no-useless-mustaches This mustache is not useless, it preserves whitespace -->
  {' · '}
{/snippet}

<div class={cn('group/container', className)} {...restProps}>
  <div class="float-right group-not-[&:hover]/container:invisible relative -top-1">
    {@render actions?.()}
  </div>
  <Headwords {entry} {respectView} class={cn('mr-1', headwordClass)} />
  {#if variantOf}
    <!-- Shown whatever the view hides: without it a variant looks like a duplicate -->
    <span class="text-muted-foreground wrap-break-word" data-no-search-highlight data-testid="preview-variant-of"
      >{`${$t`variant of ${variantOf}`} `}</span
    >
  {/if}
  {#each senses as sense (sense.id)}
    {#if numbered}
      {#if inline}
        <!-- eslint-disable-next-line svelte/no-useless-mustaches This mustache is not useless, it preserves whitespace -->
        {' '}
      {:else}
        <br />
      {/if}
    {/if}
    <span
      class={cn(highlightSenseId === sense.id && 'rounded bg-secondary')}
      data-highlighted={highlightSenseId === sense.id || undefined}
    >
      {#if numbered}
        {@render senseNumber(sense)}
      {/if}
      {#if sense.partOfSpeech}
        <i data-no-search-highlight dir="auto">{`${sense.partOfSpeech} `}</i>
      {/if}
      <span>
        {#each sense.glossesAndDefs as glossAndDef (glossAndDef.wsId)}
          <sub class="-mr-0.5" data-no-search-highlight>{glossAndDef.wsAbbr}</sub>
          {#if glossAndDef.gloss}
            <span class={glossAndDef.color} lang={glossAndDef.wsId} dir={glossAndDef.dir} data-ws={glossAndDef.wsId}
              >{`${glossAndDef.gloss}${glossAndDef.definition ? '' : ' '}`}</span
            >{glossAndDef.definition ? '; ' : ''}
          {/if}
          {#if glossAndDef.definition}
            <span class={glossAndDef.color} lang={glossAndDef.wsId} dir={glossAndDef.dir} data-ws={glossAndDef.wsId}
              >{`${glossAndDef.definition} `}</span
            >
          {/if}
          <!-- eslint-disable-next-line svelte/no-useless-mustaches This mustache is not useless, it is deliberately an empty string with no whitespace -->
          {''}
        {/each}
      </span>
      {#if !hideExamples}
        {#each sense.exampleSentences as example (example.id)}
          <span
            class={cn(highlightExampleId === example.id && 'rounded bg-primary/20')}
            data-highlighted={highlightExampleId === example.id || undefined}
          >
            {#each example.sentences as sentence, j (sentence)}
              {@const first = j === 0}
              {@const last = j === example.sentences.length - 1}
              {j > 0 ? '; ' : ''}
              {#if first}[{/if}<span
                class={sentence.color}
                lang={sentence.wsId}
                dir={sentence.dir}
                data-ws={sentence.wsId}>{sentence.text}</span
              >{last ? '] ' : ''}
            {/each}
          </span>
        {/each}
      {/if}
      {#if sense.semanticDomains.length}
        <!-- As in FieldWorks: (sem. domains: 1.6.1.2 - Bird, 5.2 - Food.) -->
        <span class="text-muted-foreground" data-no-search-highlight data-testid="preview-semantic-domains"
          >({$t`sem. domains:`}
          {#each sense.semanticDomains as domain, j (domain.id)}{j > 0 ? ', ' : ''}<bdi>{domain.label}</bdi
            >{/each}.)</span
        >
      {/if}
    </span>
  {/each}
</div>
