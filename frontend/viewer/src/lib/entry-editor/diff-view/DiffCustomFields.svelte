<script lang="ts">
  import * as Editor from '$lib/components/editor';
  import type {IRichMultiString, IWritingSystem} from '$lib/dotnet-types';
  import {customFieldWritingSystems, customTexts, isCustomFieldId, unlistedWritingSystem, type CustomFieldId, type WithCustomFields} from '$lib/views/custom-fields';
  import type {FieldId} from '$lib/views/entity-config';
  import type {TypedViewField} from '$lib/views/view-data';
  import {useViewService} from '$lib/views/view-service.svelte';
  import {useCustomFieldService, useWritingSystemService} from '$project/data';
  import {t} from 'svelte-i18n-lingui';
  import DiffRichText from './DiffRichText.svelte';

  let {fields, before, after}: {
    /** Those that aren't custom fields are left out */
    fields: TypedViewField<FieldId>[];
    before?: WithCustomFields;
    after?: WithCustomFields;
  } = $props();

  const customFieldService = useCustomFieldService();
  const writingSystemService = useWritingSystemService();
  const viewService = useViewService();
  const shown = $derived(fields.filter((field) => field.show).map((field) => field.fieldId).filter(isCustomFieldId));

  // A single text can have moved to another writing system, so it's shown in both like any other text
  function writingSystems(fieldId: CustomFieldId, texts: IRichMultiString): IWritingSystem[] {
    const {analysis, vernacular} = writingSystemService;
    const {ws = 'analysis', single = false} = customFieldService.find(fieldId) ?? {};
    const view = single ? {} : viewService.currentView;
    const {listed, unlisted} = customFieldWritingSystems({ws, single: false}, texts, {analysis, vernacular}, view);
    const all = [...listed, ...unlisted.map(unlistedWritingSystem)];
    if (!single) return all;
    const used = all.filter((ws) => ws.wsId in texts);
    return used.length ? used : all.slice(0, 1);
  }
</script>

{#each shown as fieldId (fieldId)}
  {@const old = customTexts(before, fieldId)}
  {@const now = customTexts(after, fieldId)}
  <Editor.Field.Root {fieldId}>
    <Editor.Field.Title name={customFieldService.find(fieldId)?.label ?? $t`Deleted custom field`} />
    <Editor.Field.Body subGrid>
      <DiffRichText before={old} after={now} writingSystems={writingSystems(fieldId, {...old, ...now})} />
    </Editor.Field.Body>
  </Editor.Field.Root>
{/each}
