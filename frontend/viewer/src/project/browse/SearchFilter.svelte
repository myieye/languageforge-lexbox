<script lang="ts" module>
  /**
   * Whether a search also looks in definitions, examples, notes and custom fields.
   * 'auto': on for the current search, set by the list's "more results" button, until the search box is emptied.
   * 'on': the user's own choice, for every search.
   */
  export type SearchMoreFieldsMode = 'off' | 'auto' | 'on';
</script>

<script lang="ts">
  import * as Sidebar from '$lib/components/ui/sidebar';
  import {ALL_VERNACULAR, LETTERS_ATTRIBUTE} from '$lib/special-letters/special-letters-service.svelte';
  import {ComposableInput} from '$lib/components/ui/input';
  import {t} from 'svelte-i18n-lingui';
  import {useCustomFieldService, useProjectStats} from '$project/data';
  import {isCustomFieldId, type CustomFieldId} from '$lib/views/custom-fields';
  import {pt} from '$lib/views/view-text';
  import {ViewBase} from '$lib/dotnet-types';
  import {useViewService} from '$lib/views/view-service.svelte';
  import {formatNumber} from '$lib/components/ui/format';
  import ViewT from '$lib/views/ViewT.svelte';
  import {Input} from '$lib/components/ui/input';
  import OpFilter from './filter/OpFilter.svelte';
  import {isEmptyOp} from './filter/field-filter';
  import {CUSTOM_FIELD_OPS, FILTER_FIELDS, filterFieldConfig, type FilterField} from './filter/filter-fields';
  import WsSelect from './filter/WsSelect.svelte';
  import FieldSelect from './filter/FieldSelect.svelte';
  import MissingSelect from './filter/MissingSelect.svelte';
  import SemanticDomainSelect from './filter/SemanticDomainSelect.svelte';
  import PartOfSpeechSelect from './filter/PartOfSpeechSelect.svelte';
  import PublicationSelect from './filter/PublicationSelect.svelte';
  import MorphTypeSelect from './filter/MorphTypeSelect.svelte';
  import CommentSelect from './filter/CommentSelect.svelte';
  import {sameFilter, viewDefaultMorphTypeFilter, type MorphTypeFilter} from './filter/morph-type-filter';
  import {morphTypesOf, noFilters} from './list-query';
  import {useBrowseState} from './browse-state.svelte';
  import {Icon} from '$lib/components/ui/icon';
  import Label from '$lib/components/ui/label/label.svelte';
  import {Switch} from '$lib/components/ui/switch';
  import {CheckboxItem} from '$lib/components/ui/checkbox';
  import ResponsivePopup from '$lib/components/responsive-popup/responsive-popup.svelte';
  import {IsMobile} from '$lib/hooks/is-mobile.svelte';
  import {Button, XButton} from '$lib/components/ui/button';
  import Hotkey from '$lib/components/hotkey/hotkey.svelte';
  import {useFeatures} from '$lib/services/feature-service';
  import {useReviewsInUse} from '$project/review/reviews-in-use.svelte';

  const uid = $props.id();
  const reviewsInUse = useReviewsInUse();
  const features = useFeatures();
  const stats = useProjectStats();
  const viewService = useViewService();
  const customFieldService = useCustomFieldService();
  const searchesCustomFields = $derived(customFieldService.searchable.length > 0);

  let {
    matchDiacritics = $bindable(false),
    moreFieldsMode = $bindable('off'),
    filtersActive,
    onArrowDown,
    onEnter,
  }: {
    matchDiacritics?: boolean;
    moreFieldsMode?: SearchMoreFieldsMode;
    filtersActive: boolean;
    /** Down in the search box, where it does nothing by itself */
    onArrowDown?: (searchBox: Element) => void;
    /** Enter in the search box, for when it comes quickly after Down. Returns whether it was used. */
    onEnter?: () => boolean;
  } = $props();

  const browseState = useBrowseState();
  const query = $derived(browseState.query);
  const filters = $derived(query.filters);

  let inputRef = $state<HTMLInputElement | null>(null);
  let morphTypeTrigger = $state<HTMLElement | null>(null);
  let filtersToggle = $state<HTMLElement | null>(null);

  export function focusFiltersToggle() {
    filtersToggle?.focus();
  }

  function focusSearch() {
    inputRef?.focus();
    inputRef?.select();
  }

  function onSearchKeydown(event: KeyboardEvent) {
    // Older Safari reports a composition only as keyCode 229
    if (event.isComposing || event.keyCode === 229) return;
    if (event.key === 'Enter' && onEnter?.()) event.preventDefault();
    if (event.key !== 'ArrowDown') return;
    if (event.altKey || event.ctrlKey || event.metaKey || event.shiftKey || !inputRef) return;
    event.preventDefault();
    onArrowDown?.(inputRef);
  }

  const viewBase = $derived(viewService.currentView.base);
  const morphTypes = $derived(morphTypesOf(filters, viewBase));
  function setMorphTypes(filter: MorphTypeFilter) {
    filters.morphTypes = {base: viewBase, filter};
  }
  const morphTypesAtDefault = $derived(sameFilter(morphTypes, viewDefaultMorphTypeFilter(viewBase)));
  const showLiteMorphHint = $derived(morphTypesAtDefault && viewBase === ViewBase.FwLite);

  const canReset = $derived(filtersActive || !!query.search || filters.fieldText !== '' || !morphTypesAtDefault);

  function wsTypeOf(field: FilterField | CustomFieldId) {
    return isCustomFieldId(field) ? undefined : FILTER_FIELDS[field].ws;
  }
  function opsOf(field: FilterField | CustomFieldId) {
    return isCustomFieldId(field) ? CUSTOM_FIELD_OPS : filterFieldConfig(field).ops;
  }
  const fieldEntity = $derived(isCustomFieldId(filters.field) ? customFieldService.find(filters.field)?.entity ?? 'entry' : filterFieldConfig(filters.field).entity);
  function setField(field: FilterField | CustomFieldId) {
    if (wsTypeOf(field) !== wsTypeOf(filters.field)) filters.fieldWs = undefined;
    if (!opsOf(field).includes(filters.fieldOp)) filters.fieldOp = 'contains';
    filters.field = field;
  }

  function resetFilters() {
    query.search = '';
    query.filters = noFilters();
  }

  let filtersExpanded = $state(false);
</script>

<Hotkey key="f" onHotkey={focusSearch} />

{#snippet placeholder()}
  {#if !viewService.ready}
    <!-- says "words" or "entries", depending on the view -->
  {:else if stats.current?.totalEntryCount !== undefined}
    <ViewT view={viewService.currentView} classic={$t`Search # entries`} lite={$t`Search # words`}>
      <span class="font-bold">
        {formatNumber(stats.current.totalEntryCount)}
      </span>
    </ViewT>
  {:else}
    {pt($t`Search entries`, $t`Search words`, viewService.currentView)}
  {/if}
{/snippet}

<div class="flex items-center gap-0.5">
  <Sidebar.Trigger icon="i-mdi-menu" class="aspect-square p-0" />
  <ComposableInput bind:value={query.search} bind:inputRef inputProps={{ 'aria-label': $t`Search`, [LETTERS_ATTRIBUTE]: ALL_VERNACULAR, onkeydown: onSearchKeydown }} {placeholder} autofocus class="px-1 items-center overflow-x-hidden h-12 md:h-10">
    {#snippet after()}
      {#if query.search}
        <XButton onclick={() => query.search = ''} class="bg-transparent"/>
      {/if}
      <ResponsivePopup
        bind:open={filtersExpanded}
        title={$t`Filters`}
        contentProps={{
          side: 'right', align: 'start', sideOffset: 10, alignOffset: -4,
          class: 'md:w-96'
        }}
      >
        {#snippet titleActions()}
          <Button variant="ghost" size="sm" icon="i-mdi-filter-remove-outline" onclick={resetFilters} disabled={!canReset} title={$t`Reset to view defaults`}>
            {$t`Reset`}
          </Button>
        {/snippet}
        {#snippet trigger({ props })}
          <Button {...props} bind:ref={filtersToggle} variant="ghost"
            size={IsMobile.value ? 'icon-sm' : 'icon-xs'}
            icon={filtersActive ? 'i-mdi-filter' : 'i-mdi-filter-outline'}
            aria-label={$t`Toggle filters`} />
        {/snippet}
        <div class="space-y-4">
          <div class="flex flex-col gap-1 pt-1">
            <Switch bind:checked={matchDiacritics} label={$t`Match diacritics exactly`} aria-describedby="{uid}-diacritics-hint" />
            <!-- ps-12 lines the hint up with the switch's label text -->
            <p id="{uid}-diacritics-hint" class="ps-12 max-md:-mt-2 text-xs text-muted-foreground">{$t`When off, a, á, à and ã count as the same letter.`}</p>
            <!-- Three states: off, on for this search (set from the list, shown as a dash), and always on.
                 Pressing the dash keeps it on, as a partly checked box does everywhere. -->
            <CheckboxItem
              class="mx-2 md:mx-3 data-[state=indeterminate]:border-primary data-[state=indeterminate]:text-primary"
              bind:checked={() => moreFieldsMode === 'on', (checked) => moreFieldsMode = checked ? 'on' : 'off'}
              bind:indeterminate={() => moreFieldsMode === 'auto', () => {}}
              wrap
              label={searchesCustomFields ? $t`Also search definitions, examples, notes and custom fields` : $t`Also search definitions, examples and notes`}
              aria-describedby="{uid}-more-fields-hint" />
            <!-- A visible line, not a tooltip: it has to be readable on a phone. The box's margins and ps-12 line both up with the switch above. -->
            <p id="{uid}-more-fields-hint" class="ps-12 max-md:-mt-2 text-xs text-muted-foreground">
              {#if moreFieldsMode === 'auto'}
                {$t`On for this search, from "more results". Turns off when you clear the search.`}
              {:else if searchesCustomFields}
                {pt($t`Results from definitions, example sentences, translations, notes and custom fields are listed after the entries. Needs 3 letters or more.`,
                  $t`Results from definitions, example sentences, translations, notes and custom fields are listed after the words. Needs 3 letters or more.`, viewService.currentView)}
              {:else}
                {pt($t`Results from definitions, example sentences, translations and notes are listed after the entries. Needs 3 letters or more.`,
                  $t`Results from definitions, example sentences, translations and notes are listed after the words. Needs 3 letters or more.`, viewService.currentView)}
              {/if}
            </p>
          </div>
          <div class="flex flex-col">
            <Label id="{uid}-morph-type-label" class="p-2">{$t`Morph type`}</Label>
            <MorphTypeSelect bind:value={() => morphTypes, setMorphTypes} bind:triggerRef={morphTypeTrigger} labelledBy="{uid}-morph-type-label"
              describedBy={showLiteMorphHint ? `${uid}-lite-morph-hint` : undefined} />
            {#if showLiteMorphHint}
              <p id="{uid}-lite-morph-hint" class="flex gap-1 text-xs text-muted-foreground mt-1 px-1">
                <Icon icon="i-mdi-information-outline" class="size-3.5 shrink-0 mt-px" />
                <span>
                  {$t`This view shows only whole words and phrases.`}
                  <button type="button" class="underline hover:text-foreground" onclick={() => { setMorphTypes('all'); morphTypeTrigger?.focus(); }}>{$t`Show all`}</button>
                </span>
              </p>
            {/if}
          </div>
          <div class="flex flex-col">
            <Label id="{uid}-domain-label" class="p-2">{$t`Semantic domain`}</Label>
            <SemanticDomainSelect bind:value={filters.semanticDomain} labelledBy="{uid}-domain-label" />
            <Switch
              class="mt-1.5"
              disabled={!filters.semanticDomain}
              bind:checked={filters.includeSubDomains}
              label={$t`Include subdomains`}
            />
          </div>
          <div class="flex flex-col">
            <Label id="{uid}-pos-label" class="p-2">{pt($t`Grammatical info.`, $t`Part of speech`, viewService.currentView)}</Label>
            <PartOfSpeechSelect bind:value={filters.partOfSpeech} labelledBy="{uid}-pos-label" />
          </div>
          <div class="flex flex-col">
            <Label id="{uid}-publication-label" class="p-2">{$t`Publication`}</Label>
            <PublicationSelect bind:value={filters.publication} labelledBy="{uid}-publication-label" />
          </div>
          <div class="flex flex-col">
            <Label class="p-2">{pt($t`Incomplete entries`, $t`Incomplete words`, viewService.currentView)}</Label>
            <MissingSelect bind:value={filters.missing} />
          </div>
          {#if features.comments}
            <div class="flex flex-col">
              <Label id="{uid}-comments-label" class="p-2">{$t`Comments`}</Label>
              <CommentSelect bind:value={filters.comments} labelledBy="{uid}-comments-label" />
            </div>
          {/if}
          {#if features.reviews && (reviewsInUse.current || filters.needsReview)}
            <div class="flex flex-col gap-1">
              <Switch bind:checked={() => !!filters.needsReview, (on) => filters.needsReview = on || undefined} label={$t`To review`} aria-describedby="{uid}-review-hint" />
              <p id="{uid}-review-hint" class="ps-12 max-md:-mt-2 text-xs text-muted-foreground">
                {pt($t`Entries that nobody has reviewed, or that changed since.`, $t`Words that nobody has reviewed, or that changed since.`, viewService.currentView)}
              </p>
            </div>
          {/if}
          <div class="flex flex-col">
            <Label class="p-2">{$t`Specific field`}</Label>
            <div class="flex flex-col gap-2 items-stretch">
              <!-- Side by side while both texts fit, which they don't with large text on a phone -->
              <div class="flex flex-row flex-wrap gap-2 flex-1">
                <!-- Field Picker -->
                <FieldSelect bind:value={() => filters.field, setField} />
                <!-- Writing System Picker -->
                {#if !isCustomFieldId(filters.field)}
                  <WsSelect bind:value={filters.fieldWs} wsType={FILTER_FIELDS[filters.field].ws} op={filters.fieldOp} />
                {/if}
              </div>
              <div class="flex flex-row gap-2 flex-1">
                <OpFilter bind:value={filters.fieldOp} offered={opsOf(filters.field)} entity={fieldEntity} />
                {#if !isEmptyOp(filters.fieldOp)}
                  <Input
                    bind:value={filters.fieldText}
                    placeholder={$t`Filter for...`}
                    autocorrect="off"
                    dir="auto"
                    class="flex-1"
                  />
                {/if}
              </div>
            </div>
          </div>
        </div>
      </ResponsivePopup>
    {/snippet}
  </ComposableInput>
</div>
