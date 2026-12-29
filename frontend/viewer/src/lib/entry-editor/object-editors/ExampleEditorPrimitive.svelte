<script lang="ts">
  import type {IExampleSentence} from '$lib/dotnet-types';
  import {objectTemplateAreas, useViewService} from '$lib/views/view-service.svelte';
  import {fieldRecord} from '$lib/views/view-data';
  import * as Editor from '$lib/components/editor';
  import {asString, useWritingSystemService} from '$project/data';
  import {entityConfig, type ExampleFieldId} from '../../views/entity-config';
  import {cn, draftTranslation, isDraft} from '$lib/utils';
  import type {CustomFieldId} from '$lib/views/custom-fields';
  import CustomFieldRows from './CustomFieldRows.svelte';
  import {ShownFields} from './shown-fields.svelte';
  import {tvt} from '$lib/views/view-text';
  import {RichMultiWsInput, RichWsInput} from '$lib/components/field-editors';
  import type {EditorSubGridProps} from '$lib/components/editor/editor-sub-grid.svelte';
  import {mergeProps} from 'bits-ui';
  import {initSubjectContext} from '$lib/entry-editor/object-editors/subject-context';
  import {t} from 'svelte-i18n-lingui';
  import {onceMoved} from '$lib/utils/keep-focus';

  interface Props extends Omit<EditorSubGridProps, 'onchange'> {
    example: IExampleSentence;
    readonly?: boolean;
    onchange?: (example: IExampleSentence, field: ExampleFieldId | CustomFieldId) => void;
  }

  const {
    example = $bindable(),
    readonly = false,
    onchange,
    ...rest
  }: Props = $props();

  const writingSystemService = useWritingSystemService();
  const viewService = useViewService();
  initSubjectContext(() => example);

  function onFieldChanged(field: ExampleFieldId | CustomFieldId) {
    onchange?.(example, field);
  }

  const exampleId = $derived(example.id);
  const hasTranslations = $derived(example.translations.length > 0);
  // The same one after a refresh, so that a first translation keeps its row while it is typed
  const draft = $derived.by(() => {
    void exampleId;
    return hasTranslations ? undefined : draftTranslation(() => example);
  });

  const shownFields = new ShownFields(() => example, () => viewService.currentView.exampleFields);
  const exampleFields = $derived(shownFields.current);
  const fields = $derived(fieldRecord(exampleFields));
</script>

<Editor.SubGrid {...mergeProps(rest, { class: 'gap-2', style: { gridTemplateAreas: objectTemplateAreas(exampleFields) } })}>
  <Editor.Field.Root fieldId="sentence" class={cn(fields.sentence?.show || 'hidden')}>
    <Editor.Field.Title name={$tvt(entityConfig.example.sentence.label)} helpId={entityConfig.example.sentence.helpId} />
    <Editor.Field.Body subGrid>
      <RichMultiWsInput
          onchange={() => onFieldChanged('sentence')}
          bind:value={example.sentence}
          {readonly}
          writingSystems={writingSystemService.viewVernacular(viewService.currentView)} />
    </Editor.Field.Body>
  </Editor.Field.Root>

  <Editor.Field.Root fieldId="translations" class={cn(fields.translations?.show || 'hidden', 'space-y-2 items-center')}>
    {#each (draft ? [draft] : example.translations) as translation, i (translation.id)}
      {@const title = example.translations.length > 1 ? $t`Translation ${i + 1}` : $t`Translation`}
      <Editor.SubGrid class="items-baseline">
        <Editor.Field.Title name={title} helpId={entityConfig.example.translations.helpId}/>
        <Editor.Field.Body subGrid>
          <RichMultiWsInput
            onchange={(_, value) => {
              // Later if a translation added elsewhere takes the place of the draft
              onceMoved(() => {
                if (isDraft(translation) && asString(value)) {
                  translation.saveDraft();
                }
                onFieldChanged('translations');
              });
            }}
            bind:value={translation.text}
            {readonly}
            writingSystems={writingSystemService.viewAnalysis(viewService.currentView)}/>
        </Editor.Field.Body>
      </Editor.SubGrid>
    {/each}
  </Editor.Field.Root>

  {#if writingSystemService.defaultAnalysis}
    <Editor.Field.Root fieldId="reference" class={cn(fields.reference?.show || 'hidden')}>
      <Editor.Field.Title name={$tvt(entityConfig.example.reference.label)} helpId={entityConfig.example.reference.helpId} />
      <Editor.Field.Body>
        <RichWsInput
            onchange={() => onFieldChanged('reference')}
            bind:value={example.reference}
            {readonly}
            writingSystem={writingSystemService.defaultAnalysis} />
      </Editor.Field.Body>
    </Editor.Field.Root>
  {/if}

  <CustomFieldRows object={example} fields={exampleFields} {readonly} onchange={onFieldChanged} />
</Editor.SubGrid>
