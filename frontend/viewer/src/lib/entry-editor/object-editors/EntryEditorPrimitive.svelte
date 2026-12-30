<script lang="ts">
  import * as Editor from '$lib/components/editor';
  import {untrack} from 'svelte';
  import {MorphTypeKind, ViewBase, type IEntry, type IWritingSystem} from '$lib/dotnet-types';
  import {objectTemplateAreas, useViewService} from '$lib/views/view-service.svelte';
  import {fieldRecord, isAllReadOnly} from '$lib/views/view-data';
  import {entityConfig, type EntryFieldId} from '../../views/entity-config';
  import {cn} from '$lib/utils';
  import {useComplexFormTypes, usePublications, useWritingSystemService} from '$project/data';
  import {MultiSelect, MultiWsInput, RichMultiWsInput, Select, type WsInputNote} from '$lib/components/field-editors';
  import ComplexFormComponents from '../field-editors/ComplexFormComponents.svelte';
  import ComplexForms from '../field-editors/ComplexForms.svelte';
  import VariantLinks from '../field-editors/VariantLinks.svelte';
  import AlternateForms from '../field-editors/AlternateForms.svelte';
  import {useAlternateForms} from '../allomorphs.svelte';
  import type {EditorSubGridProps} from '$lib/components/editor/editor-sub-grid.svelte';
  import {mergeProps} from 'bits-ui';
  import {initSubjectContext} from '$lib/entry-editor/object-editors/subject-context';
  import type {Snippet} from 'svelte';
  import type {CustomFieldId} from '$lib/views/custom-fields';
  import CustomFieldRows from './CustomFieldRows.svelte';
  import {ShownFields} from './shown-fields.svelte';
  import {pt, tvt} from '$lib/views/view-text';
  import {morphTypeLabel, useMorphTypesService} from '$project/data/morph-types.svelte';
  import {morphTypeChangeProblem} from '$project/data/morph-type-change';
  import {morphTypeGroup, morphTypeGroupIndex} from '$project/data/morph-type-groups';
  import {t} from 'svelte-i18n-lingui';

  interface Props extends Omit<EditorSubGridProps, 'onchange'> {
    entry: IEntry;
    readonly?: boolean;
    autofocus?: boolean;
    modalMode?: boolean;
    onchange?: (entry: IEntry, field: EntryFieldId | CustomFieldId) => void;
    publishInDescription?: Snippet;
    /** A new entry can get any morph type, an existing one only those FieldWorks can change it to without losing data */
    newEntry?: boolean;
    /** Shows that the word could be recorded when the project has no audio */
    offerAudio?: boolean;
    lexemeFormNotes?: Partial<Record<string, WsInputNote>>;
    /** Defaults to the view's vernacular writing systems */
    lexemeFormWs?: IWritingSystem[];
  }

  const {
    entry = $bindable(),
    onchange,
    readonly = false,
    autofocus = false,
    modalMode = false,
    publishInDescription,
    newEntry = false,
    offerAudio = false,
    lexemeFormNotes,
    lexemeFormWs,
    ...rest
  }: Props = $props();

  const writingSystemService = useWritingSystemService();
  const complexFormTypes = useComplexFormTypes();
  const publications = usePublications();
  const viewService = useViewService();
  const morphTypes = useMorphTypesService();
  initSubjectContext(() => entry);

  function onFieldChanged(field: EntryFieldId | CustomFieldId) {
    onchange?.(entry, field);
  }

  // Read-only protects what is there, and a word that was only recorded or photographed has no text yet. Looked at when
  // the word is opened: somebody who writes it down can still correct what they typed until they leave it.
  const entryId = $derived(entry.id);
  const openedWithoutText = $derived.by(() => {
    void entryId;
    return untrack(() => !writingSystemService.vernacularNoAudio.some(({wsId}) => entry.lexemeForm[wsId] || entry.citationForm[wsId]));
  });

  const shownFields = new ShownFields(() => entry, () => viewService.currentView.entryFields);
  const entryFields = $derived(shownFields.current);
  const fields = $derived(fieldRecord(entryFields));
  const lexemeFormWritingSystems = $derived(lexemeFormWs ?? writingSystemService.viewVernacular(viewService.currentView));
  // Not one of the view's fields: those come from Entry, and custom views would offer it where it can't show
  const alternateForms = useAlternateForms(() => !modalMode && viewService.currentView.base === ViewBase.FieldWorks ? entry : undefined);
  // So a view can only make them read-only along with all fields of the word
  const allomorphsReadonly = $derived(readonly || isAllReadOnly(viewService.currentView.entryFields));
  const showAllomorphs = $derived(!!alternateForms.current.length || alternateForms.failed || (!allomorphsReadonly && !!alternateForms.newType));
  const gridFields = $derived(entryFields.flatMap((field: {fieldId: string; show: boolean}) =>
    field.fieldId === 'variants' ? [field, {fieldId: 'allomorphs', show: showAllomorphs}] : field));

  // Without it, a word that is shown differently elsewhere looks like it has a typo here
  const citationFormNotes = $derived.by(() => {
    const notes: Partial<Record<string, WsInputNote>> = {};
    if (fields.citationForm?.show) return notes;
    const label = pt($tvt(entityConfig.entry.citationForm.label), viewService.currentView);
    for (const {wsId, isAudio} of lexemeFormWritingSystems) {
      const citationForm = entry.citationForm[wsId]?.trim();
      if (isAudio || !citationForm || citationForm === entry.lexemeForm[wsId]?.trim()) continue;
      if (writingSystemService.headword(entry, wsId) === writingSystemService.headword({...entry, citationForm: {}}, wsId)) continue;
      notes[wsId] = {message: `${label}:`, value: citationForm, severity: 'info'};
    }
    return notes;
  });
  const morphTypeOptions = $derived(morphTypes.current
    .filter(mt => mt.kind !== MorphTypeKind.Unknown)
    .map(mt => ({mt, group: morphTypeGroupIndex(mt.kind), label: morphTypeLabel(mt, writingSystemService)}))
    .toSorted((a, b) => a.group - b.group || a.label.localeCompare(b.label))
    .map(({mt}) => mt));

  function morphTypeDisabledReason(kind: MorphTypeKind): string | undefined {
    if (newEntry) return undefined;
    switch (morphTypeChangeProblem(entry, kind, !!alternateForms.current.length)) {
      case 'unsupported': return $t`Only in FieldWorks`;
      case 'hasComponents': return $t`Remove the components first`;
      case 'hasAllomorphs': return $t`Change the allomorphs too, in FieldWorks`;
    }
  }
  const canChangeMorphType = $derived(morphTypeOptions
    .some(mt => mt.kind !== entry.morphType && !morphTypeDisabledReason(mt.kind)));
</script>

<Editor.SubGrid {...mergeProps(rest, { class: 'gap-2', style: { gridTemplateAreas: objectTemplateAreas(gridFields) } })}>
  <Editor.Field.Root fieldId="lexemeForm" class={cn(fields.lexemeForm?.show || 'hidden')}>
    <Editor.Field.Title name={$tvt(entityConfig.entry.lexemeForm.label)} helpId={entityConfig.entry.lexemeForm.helpId} />
    <Editor.Field.Body subGrid>
      <MultiWsInput
          onchange={() => onFieldChanged('lexemeForm')}
          bind:value={entry.lexemeForm}
          {readonly}
          {autofocus}
          notes={{...citationFormNotes, ...lexemeFormNotes}}
          {offerAudio}
          fillable={openedWithoutText}
          writingSystems={lexemeFormWritingSystems} />
    </Editor.Field.Body>
  </Editor.Field.Root>

  <Editor.Field.Root fieldId="morphType" class={cn(fields.morphType?.show || 'hidden')}>
    <Editor.Field.Title name={$tvt(entityConfig.entry.morphType.label)} helpId={entityConfig.entry.morphType.helpId} />
    <Editor.Field.Body>
      <Select
        value={morphTypes.byKind(entry.morphType)}
        options={morphTypeOptions}
        labelSelector={(mt) => morphTypeLabel(mt, writingSystemService)}
        idSelector="id"
        groupSelector={(mt) => $t(morphTypeGroup(mt.kind).label)}
        disabledReason={(mt) => morphTypeDisabledReason(mt.kind)}
        readonly={readonly || !canChangeMorphType}
        onchange={(mt) => {
          if (!mt) return;
          entry.morphType = mt.kind;
          onFieldChanged('morphType');
        }} />
    </Editor.Field.Body>
  </Editor.Field.Root>

  <Editor.Field.Root fieldId="citationForm" class={cn(fields.citationForm?.show || 'hidden')}>
    <Editor.Field.Title name={$tvt(entityConfig.entry.citationForm.label)} helpId={entityConfig.entry.citationForm.helpId} />
    <Editor.Field.Body subGrid>
      <MultiWsInput
          onchange={() => onFieldChanged('citationForm')}
          bind:value={entry.citationForm}
          {readonly}
          autofocus={autofocus && !fields.lexemeForm?.show}
          writingSystems={writingSystemService.viewVernacular(viewService.currentView)} />
    </Editor.Field.Body>
  </Editor.Field.Root>

  {#if !modalMode}
    <Editor.Field.Root fieldId="complexForms" class={cn(fields.complexForms?.show || 'hidden')}>
      <Editor.Field.Title name={$tvt(entityConfig.entry.complexForms.label)} helpId={entityConfig.entry.complexForms.helpId} />
      <Editor.Field.Body>
        <ComplexForms onchange={() => onFieldChanged('complexForms')}
                      bind:value={entry.complexForms}
                      {readonly}
                      {entry} />
      </Editor.Field.Body>
    </Editor.Field.Root>

    <Editor.Field.Root fieldId="components" class={cn(fields.components?.show || 'hidden')}>
      <Editor.Field.Title name={$tvt(entityConfig.entry.components.label)} helpId={entityConfig.entry.components.helpId} />
      <Editor.Field.Body>
        <ComplexFormComponents
          onchange={() => onFieldChanged('components')}
          bind:value={entry.components}
          {readonly}
          {entry} />
      </Editor.Field.Body>
    </Editor.Field.Root>

    <Editor.Field.Root fieldId="complexFormTypes" class={cn(fields.complexFormTypes?.show || 'hidden')}>
      <Editor.Field.Title name={$tvt(entityConfig.entry.complexFormTypes.label)} helpId={entityConfig.entry.complexFormTypes.helpId} />
      <Editor.Field.Body>
        <MultiSelect
          onchange={() => onFieldChanged('complexFormTypes')}
          bind:values={entry.complexFormTypes}
          sortValuesBy="selectionOrder"
          options={complexFormTypes.current}
          labelSelector={(cft) => writingSystemService.pickBestAlternative(cft.name, 'analysis')}
          {readonly}
          idSelector="id" />
      </Editor.Field.Body>
    </Editor.Field.Root>

    <Editor.Field.Root fieldId="variantOf" class={cn(fields.variantOf?.show || 'hidden')}>
      <Editor.Field.Title name={$tvt(entityConfig.entry.variantOf.label)} helpId={entityConfig.entry.variantOf.helpId} />
      <Editor.Field.Body>
        <VariantLinks
          field="variantOf"
          onchange={() => onFieldChanged('variantOf')}
          bind:value={entry.variantOf}
          {readonly}
          {entry} />
      </Editor.Field.Body>
    </Editor.Field.Root>

    <Editor.Field.Root fieldId="variants" class={cn(fields.variants?.show || 'hidden')}>
      <Editor.Field.Title name={$tvt(entityConfig.entry.variants.label)} helpId={entityConfig.entry.variants.helpId} />
      <Editor.Field.Body>
        <VariantLinks
          field="variants"
          onchange={() => onFieldChanged('variants')}
          bind:value={entry.variants}
          {readonly}
          {entry} />
      </Editor.Field.Body>
    </Editor.Field.Root>

    {#if showAllomorphs}
      <Editor.Field.Root style="grid-area: allomorphs" data-field-id="allomorphs">
        <Editor.Field.Title name={$t`Allomorphs`} />
        <Editor.Field.Body>
          <AlternateForms {alternateForms} {entry} readonly={allomorphsReadonly} />
        </Editor.Field.Body>
      </Editor.Field.Root>
    {/if}
  {/if}

  <Editor.Field.Root fieldId="literalMeaning" class={cn(fields.literalMeaning?.show || 'hidden')}>
    <Editor.Field.Title name={$tvt(entityConfig.entry.literalMeaning.label)} helpId={entityConfig.entry.literalMeaning.helpId} />
    <Editor.Field.Body subGrid>
      <RichMultiWsInput
          onchange={() => onFieldChanged('literalMeaning')}
          bind:value={entry.literalMeaning}
          {readonly}
          writingSystems={writingSystemService.viewAnalysis(viewService.currentView)} />
    </Editor.Field.Body>
  </Editor.Field.Root>

  <Editor.Field.Root fieldId="note" class={cn(fields.note?.show || 'hidden')}>
    <Editor.Field.Title name={$tvt(entityConfig.entry.note.label)} helpId={entityConfig.entry.note.helpId} />
    <Editor.Field.Body subGrid>
      <RichMultiWsInput
          onchange={() => onFieldChanged('note')}
          bind:value={entry.note}
          {readonly}
          writingSystems={writingSystemService.viewAnalysis(viewService.currentView)} />
    </Editor.Field.Body>
  </Editor.Field.Root>

  <Editor.Field.Root fieldId="publishIn" class={cn(fields.publishIn?.show || 'hidden')}>
    <Editor.Field.Title name={$tvt(entityConfig.entry.publishIn.label)} helpId={entityConfig.entry.publishIn.helpId} />
    <Editor.Field.Body>
      <MultiSelect
          onchange={() => onFieldChanged('publishIn')}
          bind:values={entry.publishIn}
          options={publications.current}
          labelSelector={(pub) => publications.getLabel(pub)}
          idSelector="id"
          sortValuesBy="optionOrder"
          {readonly} />
      {@render publishInDescription?.()}
    </Editor.Field.Body>
  </Editor.Field.Root>

  <CustomFieldRows object={entry} {shownFields} {readonly} onchange={onFieldChanged} />
</Editor.SubGrid>
