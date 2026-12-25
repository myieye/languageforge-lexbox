<script lang="ts">
  import * as Editor from '$lib/components/editor';
  import type {EditorSubGridProps} from '$lib/components/editor/editor-sub-grid.svelte';
  import {MultiSelect, MultiWsInput, RichMultiWsInput} from '$lib/components/field-editors';
  import type {IEntry, ISense} from '$lib/dotnet-types';
  import {initSubjectContext} from '$lib/entry-editor/object-editors/subject-context';
  import {cn} from '$lib/utils';
  import {objectTemplateAreas, showsSenseComplexForms, useViewService} from '$lib/views/view-service.svelte';
  import {fieldRecord} from '$lib/views/view-data';
  import CustomFieldRows from './CustomFieldRows.svelte';
  import {useSemanticDomainSearch, useSemanticDomains, useWritingSystemService, useViewCustomFields} from '$project/data';
  import {mergeProps} from 'bits-ui';
  import type {Snippet} from 'svelte';
  import {entityConfig, type EntityFields} from '../../views/entity-config';
  import {tvt} from '$lib/views/view-text';
  import PartOfSpeechPicker from '../field-editors/PartOfSpeechPicker.svelte';
  import PicturesEditor from '../field-editors/PicturesEditor.svelte';
  import ComplexForms from '../field-editors/ComplexForms.svelte';

  interface Props extends Omit<EditorSubGridProps, 'onchange'> {
    sense: ISense;
    /** The sense's complex forms are stored on its entry, so they're only shown when it's passed */
    entry?: IEntry;
    readonly?: boolean;
    modalMode?: boolean;
    onchange?: (sense: ISense, field: EntityFields<'sense'> | 'customFields') => void;
    partOfSpeechDescription?: Snippet;
    semanticDomainsDescription?: Snippet;
  };

  const {
    sense = $bindable(),
    entry = $bindable(),
    readonly = false,
    modalMode = false,
    onchange,
    partOfSpeechDescription,
    semanticDomainsDescription,
    ...rest
  }: Props = $props();

  const writingSystemService = useWritingSystemService();
  const semanticDomains = useSemanticDomains();
  const domainSearch = useSemanticDomainSearch();
  const viewService = useViewService();
  initSubjectContext(() => sense);
  function onFieldChanged(field: EntityFields<'sense'> | 'customFields') {
    onchange?.(sense, field);
  }

  const senseFields = $derived(viewService.currentView.senseFields);
  const fields = $derived(fieldRecord(senseFields));
  // They're stored on the entry, so they need it; modals leave them out
  const showComplexForms = $derived(!!entry && !modalMode && showsSenseComplexForms(viewService.currentView));
  const gridFields = $derived.by(() => {
    if (!showComplexForms) return senseFields;
    const beforePictures = senseFields.findIndex(f => f.fieldId === 'pictures');
    const at = beforePictures < 0 ? senseFields.length : beforePictures;
    return [...senseFields.slice(0, at), {fieldId: 'complexForms', show: true}, ...senseFields.slice(at)];
  });
  const viewCustomFields = useViewCustomFields();
  const customFields = $derived(viewCustomFields('sense'));
</script>

<Editor.SubGrid {...mergeProps(rest, { class: 'gap-2', style: { gridTemplateAreas: objectTemplateAreas([...gridFields, ...customFields]) } })}>
  <Editor.Field.Root fieldId="gloss" class={cn(fields.gloss?.show || 'hidden')}>
    <Editor.Field.Title name={$tvt(entityConfig.sense.gloss.label)} helpId={entityConfig.sense.gloss.helpId} />
    <Editor.Field.Body subGrid>
      <MultiWsInput
          onchange={() => onFieldChanged('gloss')}
          bind:value={sense.gloss}
          {readonly}
          writingSystems={writingSystemService.viewAnalysis(viewService.currentView)} />
    </Editor.Field.Body>
  </Editor.Field.Root>

  <Editor.Field.Root fieldId="definition" class={cn(fields.definition?.show || 'hidden')}>
    <Editor.Field.Title name={$tvt(entityConfig.sense.definition.label)} helpId={entityConfig.sense.definition.helpId} />
    <Editor.Field.Body subGrid>
      <RichMultiWsInput
          onchange={() => onFieldChanged('definition')}
          bind:value={sense.definition}
          {readonly}
          writingSystems={writingSystemService.viewAnalysis(viewService.currentView)} />
    </Editor.Field.Body>
  </Editor.Field.Root>

  <Editor.Field.Root fieldId="partOfSpeechId" class={cn(fields.partOfSpeechId?.show || 'hidden')}>
    <Editor.Field.Title name={$tvt(entityConfig.sense.partOfSpeechId.label)} helpId={entityConfig.sense.partOfSpeechId.helpId}/>
    <Editor.Field.Body>
      <PartOfSpeechPicker
          onchange={() => {
            sense.partOfSpeechId = sense.partOfSpeech?.id;
            onFieldChanged('partOfSpeechId');
          }}
          bind:value={sense.partOfSpeech}
          {readonly} />
      {@render partOfSpeechDescription?.()}
    </Editor.Field.Body>
  </Editor.Field.Root>

  <Editor.Field.Root fieldId="semanticDomains" class={cn(fields.semanticDomains?.show || 'hidden')}>
    <Editor.Field.Title name={$tvt(entityConfig.sense.semanticDomains.label)} helpId={entityConfig.sense.semanticDomains.helpId} />
    <Editor.Field.Body>
      <MultiSelect
          onchange={() => onFieldChanged('semanticDomains')}
          bind:values={sense.semanticDomains}
          options={semanticDomains.current}
          labelSelector={domainSearch.label}
          search={domainSearch.search}
          idSelector="id"
          sortValuesBy="optionOrder"
          {readonly} />
      {@render semanticDomainsDescription?.()}
    </Editor.Field.Body>
  </Editor.Field.Root>

  {#if entry && showComplexForms}
    <Editor.Field.Root fieldId="complexForms">
      <Editor.Field.Title name={$tvt(entityConfig.sense.complexForms.label)} helpId={entityConfig.sense.complexForms.helpId} />
      <Editor.Field.Body>
        <ComplexForms onchange={() => onFieldChanged('complexForms')}
                      bind:value={entry.complexForms}
                      {readonly}
                      {entry}
                      {sense} />
      </Editor.Field.Body>
    </Editor.Field.Root>
  {/if}

  <Editor.Field.Root fieldId="pictures" class={cn(fields.pictures?.show || 'hidden')}>
    <Editor.Field.Title name={$tvt(entityConfig.sense.pictures.label)} helpId={entityConfig.sense.pictures.helpId} />
    <Editor.Field.Body>
      <PicturesEditor bind:pictures={() => sense.pictures ?? [], (v) => (sense.pictures = v)} entryId={sense.entryId} senseId={sense.id} {readonly} />
    </Editor.Field.Body>
  </Editor.Field.Root>

  <CustomFieldRows object={sense} fields={customFields} {readonly} onchange={() => onFieldChanged('customFields')} />
</Editor.SubGrid>
