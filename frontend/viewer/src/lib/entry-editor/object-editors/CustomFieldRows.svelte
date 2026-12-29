<script lang="ts">
  import {customTexts, isCustomFieldId, setCustomTexts, type CustomFieldId, type WithCustomFields} from '$lib/views/custom-fields';
  import type {FieldId} from '$lib/views/entity-config';
  import type {TypedViewField} from '$lib/views/view-data';
  import {useCustomFieldService} from '$project/data';
  import type {IRichMultiString} from '$lib/dotnet-types';
  import CustomFieldEditor from './CustomFieldEditor.svelte';

  interface Props {
    object: WithCustomFields & {id: string};
    /** Those that aren't custom fields are left out */
    fields: TypedViewField<FieldId>[];
    readonly?: boolean;
    onchange?: (fieldId: CustomFieldId) => void;
  }

  const {object, fields, readonly = false, onchange}: Props = $props();

  const customFieldService = useCustomFieldService();
  const shown = $derived(fields.filter((field) => field.show).map((field) => field.fieldId).filter(isCustomFieldId));

  function save(objectId: string, fieldId: CustomFieldId, texts: IRichMultiString) {
    // An editor that is removed because another object is shown still hands in what was typed
    if (object.id !== objectId) return;
    setCustomTexts(object, fieldId, texts);
    onchange?.(fieldId);
  }
</script>

<!-- An editor belongs to one object, so that what it remembers can't end up in another one -->
{#each shown.map((fieldId) => ({fieldId, objectId: object.id})) as {fieldId, objectId} (`${objectId} ${fieldId}`)}
  {@const field = customFieldService.find(fieldId)}
  {#if field}
    <CustomFieldEditor
      {field}
      texts={customTexts(object, fieldId) ?? {}}
      {readonly}
      onchange={(texts) => save(objectId, fieldId, texts)}
    />
  {/if}
{/each}
