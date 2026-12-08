<script lang="ts">
  import * as Sidebar from '$lib/components/ui/sidebar';
  import {ComposableInput} from '$lib/components/ui/input';
  import {t} from 'svelte-i18n-lingui';
  import {useProjectStats, useWritingSystemService} from '$project/data';
  import {pt} from '$lib/views/view-text';
  import {ViewBase} from '$lib/dotnet-types';
  import {useViewService} from '$lib/views/view-service.svelte';
  import {formatNumber} from '$lib/components/ui/format';
  import ViewT from '$lib/views/ViewT.svelte';
  import {Input} from '$lib/components/ui/input';
  import OpFilter from './filter/OpFilter.svelte';
  import {fieldFilterClause} from './filter/field-filter';
  import WsSelect from './filter/WsSelect.svelte';
  import FieldSelect from './filter/FieldSelect.svelte';
  import MissingSelect from './filter/MissingSelect.svelte';
  import SemanticDomainSelect from './filter/SemanticDomainSelect.svelte';
  import PartOfSpeechSelect from './filter/PartOfSpeechSelect.svelte';
  import PublicationSelect from './filter/PublicationSelect.svelte';
  import MorphTypeSelect from './filter/MorphTypeSelect.svelte';
  import CommentSelect from './filter/CommentSelect.svelte';
  import {sameFilter, toGridify, viewDefaultMorphTypeFilter} from './filter/morph-type-filter';
  import {watch} from 'runed';
  import {Icon} from '$lib/components/ui/icon';
  import Label from '$lib/components/ui/label/label.svelte';
  import {Switch} from '$lib/components/ui/switch';
  import ResponsivePopup from '$lib/components/responsive-popup/responsive-popup.svelte';
  import {IsMobile} from '$lib/hooks/is-mobile.svelte';
  import {Button, XButton} from '$lib/components/ui/button';
  import Hotkey from '$lib/components/hotkey/hotkey.svelte';
  import {useFeatures} from '$lib/services/feature-service';
  import {useBrowseState} from './browse-state.svelte';

  const uid = $props.id();
  const features = useFeatures();
  const stats = useProjectStats();
  const viewService = useViewService();
  const wsService = useWritingSystemService();
  const browseState = useBrowseState();

  let {
    matchDiacritics = $bindable(false),
    gridifyFilter = $bindable(undefined),
    userFilterActive = $bindable(false),
  }: {
    matchDiacritics?: boolean;
    gridifyFilter?: string;
    userFilterActive?: boolean;
  } = $props();

  let inputRef = $state<HTMLInputElement | null>(null);
  let morphTypeTrigger = $state<HTMLElement | null>(null);
  let filterActive = $state(false);
  const fieldWritingSystems = $derived(browseState.selectedField
    ? wsService.pickWritingSystems(browseState.selectedField.ws).map(ws => ws.wsId)
    : []);
  const selectedWs = $derived(browseState.selectedWs?.filter(ws => fieldWritingSystems.includes(ws)) ?? fieldWritingSystems);

  function focusSearch() {
    inputRef?.focus();
    inputRef?.select();
  }

  const viewBase = $derived(viewService.currentView.base);
  const morphTypes = $derived(browseState.morphTypes(viewBase));
  // Views act as presets: switching view base replaces the morph type filter, even one the user cleared
  watch(() => viewBase, () => {
    browseState.setMorphTypes(viewBase, viewDefaultMorphTypeFilter(viewBase));
  }, {lazy: true});

  const morphTypesAtDefault = $derived(sameFilter(morphTypes, viewDefaultMorphTypeFilter(viewBase)));
  const showLiteMorphHint = $derived(morphTypesAtDefault && viewService.currentView.base === ViewBase.FwLite);

  $effect(() => {
    const {missingField, selectedField, fieldFilterValue, filterOp, semanticDomain, includeSubDomains,
      partOfSpeech, publication, commentFilter} = browseState;
    let newFilter: string[] = [];
    switch (missingField?.id) {
      case 'examples': newFilter.push('Senses.ExampleSentences=null'); break;
      case 'translations': newFilter.push('Senses.ExampleSentences.Translations=null'); break;
      case 'senses': newFilter.push('Senses=null'); break;
      case 'partOfSpeech': newFilter.push('Senses.PartOfSpeechId='); break;
      case 'semanticDomains': newFilter.push('Senses.SemanticDomains=null'); break;
      case 'publication': newFilter.push('PublishIn=null'); break;
    }

    if (selectedField && fieldFilterValue && selectedWs.length > 0) {
      newFilter.push(fieldFilterClause(selectedField.id, selectedWs, filterOp, fieldFilterValue, matchDiacritics));
    }

    if (semanticDomain) {
      newFilter.push(`Senses.SemanticDomains.Code${includeSubDomains ? '^' : '='}${semanticDomain.code}`);
    }

    if (partOfSpeech) {
      newFilter.push(`Senses.PartOfSpeechId=${partOfSpeech.id}`);
    }

    if (publication) {
      newFilter.push(`PublishIn.Id=${publication.id}`);
    }

    switch (commentFilter) {
      case 'any': newFilter.push('CommentThreads!=null'); break;
      case 'unread': newFilter.push('UnreadComments!=null'); break;
      case 'unresolved': newFilter.push('OpenCommentThreads!=null'); break;
    }

    // all user selected filters should be before this line!
    userFilterActive = newFilter.length > 0;

    const morphTypeFilter = toGridify(morphTypes);
    if (morphTypeFilter) newFilter.push(morphTypeFilter);

    filterActive = newFilter.length > 0;
    gridifyFilter = newFilter.join(', ');
  });

  const canReset = $derived(userFilterActive || !!browseState.search || browseState.fieldFilterValue !== '' || !morphTypesAtDefault);

  let filtersExpanded = $state(false);
</script>

<Hotkey key="f" onHotkey={focusSearch} />

{#snippet placeholder()}
  {#if stats.current?.totalEntryCount !== undefined}
    <ViewT view={viewService.currentView} classic={$t`Filter # entries`} lite={$t`Filter # words`}>
      <span class="font-bold">
        {formatNumber(stats.current.totalEntryCount)}
      </span>
    </ViewT>
  {:else}
    {pt($t`Filter entries`, $t`Filter words`, viewService.currentView)}
  {/if}
{/snippet}

<div class="flex items-center gap-0.5">
  <Sidebar.Trigger icon="i-mdi-menu" class="aspect-square p-0" />
  <ComposableInput bind:value={browseState.search} bind:inputRef inputProps={{ 'aria-label': $t`Filter` }} {placeholder} autofocus class="px-1 items-center overflow-x-hidden h-12 md:h-10">
    {#snippet after()}
      {#if browseState.search}
        <XButton onclick={() => browseState.search = ''} class="bg-transparent"/>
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
          <Button variant="ghost" size="sm" icon="i-mdi-filter-remove-outline" onclick={() => browseState.resetFilters()} disabled={!canReset} title={$t`Reset to view defaults`}>
            {$t`Reset`}
          </Button>
        {/snippet}
        {#snippet trigger({ props })}
          <Button {...props} variant="ghost"
            size={IsMobile.value ? 'icon-sm' : 'icon-xs'}
            icon={filterActive ? 'i-mdi-filter' : 'i-mdi-filter-outline'}
            aria-label={$t`Toggle filters`} />
        {/snippet}
        <div class="space-y-4">
          <div class="flex flex-col gap-1 pt-1">
            <Switch bind:checked={matchDiacritics} label={$t`Match diacritics exactly`} aria-describedby="{uid}-diacritics-hint" />
            <!-- ps-12 lines the hint up with the switch's label text -->
            <p id="{uid}-diacritics-hint" class="ps-12 max-md:-mt-2 text-xs text-muted-foreground">{$t`When off, a, á, à and ã count as the same letter.`}</p>
          </div>
          <div class="flex flex-col">
            <Label id="{uid}-morph-type-label" class="p-2">{$t`Morph type`}</Label>
            <MorphTypeSelect bind:value={() => morphTypes, (v) => browseState.setMorphTypes(viewBase, v)} bind:triggerRef={morphTypeTrigger} labelledBy="{uid}-morph-type-label"
              describedBy={showLiteMorphHint ? `${uid}-lite-morph-hint` : undefined} />
            {#if showLiteMorphHint}
              <p id="{uid}-lite-morph-hint" class="flex gap-1 text-xs text-muted-foreground mt-1 px-1">
                <Icon icon="i-mdi-information-outline" class="size-3.5 shrink-0 mt-px" />
                <span>
                  {$t`This view shows only whole words and phrases.`}
                  <button type="button" class="underline hover:text-foreground" onclick={() => { browseState.setMorphTypes(viewBase, 'all'); morphTypeTrigger?.focus(); }}>{$t`Show all`}</button>
                </span>
              </p>
            {/if}
          </div>
          <div class="flex flex-col">
            <Label class="p-2">{$t`Semantic domain`}</Label>
            <SemanticDomainSelect bind:value={browseState.semanticDomain} />
            <Switch
              class="mt-1.5"
              disabled={!browseState.semanticDomain}
              bind:checked={browseState.includeSubDomains}
              label={$t`Include subdomains`}
            />
          </div>
          <div class="flex flex-col">
            <Label class="p-2">{pt($t`Grammatical info.`, $t`Part of speech`, viewService.currentView)}</Label>
            <PartOfSpeechSelect bind:value={browseState.partOfSpeech} />
          </div>
          <div class="flex flex-col">
            <Label class="p-2">{$t`Publication`}</Label>
            <PublicationSelect bind:value={browseState.publication} />
          </div>
          <div class="flex flex-col">
            <Label class="p-2">{$t`Incomplete entries`}</Label>
            <MissingSelect bind:value={browseState.missingField} />
          </div>
          {#if features.comments}
            <div class="flex flex-col">
              <Label id="{uid}-comments-label" class="p-2">{$t`Comments`}</Label>
              <CommentSelect bind:value={browseState.commentFilter} labelledBy="{uid}-comments-label" />
            </div>
          {/if}
          <div class="flex flex-col">
            <Label class="p-2">{$t`Specific field`}</Label>
            <div class="flex flex-col gap-2 items-stretch">
              <div class="flex flex-row gap-2 flex-1">
                <!-- Field Picker -->
                <FieldSelect bind:value={browseState.selectedField} />
                <!-- Writing System Picker -->
                <WsSelect bind:value={() => selectedWs, (v) => browseState.selectedWs = v} wsType={browseState.selectedField?.ws} />
              </div>
              <div class="flex flex-row gap-2 flex-1">
                <OpFilter bind:value={browseState.filterOp} />
                <Input
                  bind:value={browseState.fieldFilterValue}
                  placeholder={$t`Filter for...`}
                  class="flex-1"
                />
              </div>
            </div>
          </div>
        </div>
      </ResponsivePopup>
    {/snippet}
  </ComposableInput>
</div>
