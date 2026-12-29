<script lang="ts">
  import {customTexts, isCustomFieldId, setCustomTexts, type CustomFieldId, type WithCustomFields} from '$lib/views/custom-fields';
  import type {FieldId} from '$lib/views/entity-config';
  import type {TypedViewField} from '$lib/views/view-data';
  import {useCustomFieldService} from '$project/data';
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
</script>

{#each shown as fieldId (fieldId)}
  {@const field = customFieldService.find(fieldId)}
  {#if field}
    <CustomFieldEditor
      {field}
      objectId={object.id}
      {readonly}
      bind:texts={() => customTexts(object, fieldId) ?? {}, (texts) => setCustomTexts(object, fieldId, texts)}
      onchange={() => onchange?.(fieldId)}
    />
  {/if}
{/each}
