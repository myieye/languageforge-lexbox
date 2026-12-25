<script lang="ts">
  import * as Editor from '$lib/components/editor';
  import {RichMultiWsInput} from '$lib/components/field-editors';
  import type {IEntry, IExampleSentence, IRichMultiString, ISense, IWritingSystem} from '$lib/dotnet-types';
  import type {CustomField} from '$lib/views/custom-fields';
  import {useViewService} from '$lib/views/view-service.svelte';
  import {asString, useWritingSystemService} from '$project/data';

  interface Props {
    object: IEntry | ISense | IExampleSentence;
    fields: CustomField[];
    readonly?: boolean;
    onchange?: () => void;
  }

  const {object = $bindable(), fields, readonly = false, onchange}: Props = $props();

  const writingSystemService = useWritingSystemService();
  const view = $derived(useViewService().currentView);

  function writingSystems({text, single}: CustomField, value: IRichMultiString): IWritingSystem[] {
    const all = text.ws === 'vernacular' ? writingSystemService.viewVernacular(view) : writingSystemService.viewAnalysis(view);
    if (!single) return all;
    const used = writingSystemService.uniqueWritingSystems().find((ws) => ws.wsId in value);
    return used ? [used] : all.filter((ws) => !ws.isAudio).slice(0, 1);
  }

  // Without its empty texts, as the backend returns it
  function store(fieldId: string, value: IRichMultiString) {
    const texts = Object.fromEntries(Object.entries(value).filter(([, text]) => asString(text)));
    object.customFields ??= {texts: {}};
    if (Object.keys(texts).length) object.customFields.texts[fieldId] = texts;
    else delete object.customFields.texts[fieldId];
    onchange?.();
  }
</script>

{#each fields as field (field.fieldId)}
  {@const value = {...object.customFields?.texts[field.fieldId]}}
  <Editor.Field.Root fieldId={field.fieldId}>
    <!-- Not translated: the project's own words -->
    <Editor.Field.Title name={field.label} />
    <Editor.Field.Body subGrid>
      <RichMultiWsInput
        {value}
        onchange={(_ws, _text, changed) => store(field.fieldId, changed)}
        {readonly}
        writingSystems={writingSystems(field, value)}
      />
    </Editor.Field.Body>
  </Editor.Field.Root>
{/each}
