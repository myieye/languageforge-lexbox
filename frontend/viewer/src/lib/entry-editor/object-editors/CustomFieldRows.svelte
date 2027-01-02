<script lang="ts">
  import {customTexts, isCustomFieldId, setCustomTexts, type CustomFieldId, type WithCustomFields} from '$lib/views/custom-fields';
  import type {FieldId} from '$lib/views/entity-config';
  import {useCustomFieldService} from '$project/data';
  import type {IRichMultiString} from '$lib/dotnet-types';
  import CustomFieldEditor from './CustomFieldEditor.svelte';
  import MoreFieldsMenu from './MoreFieldsMenu.svelte';
  import type {ShownFields} from './shown-fields.svelte';

  interface Props {
    object: WithCustomFields & {id: string};
    /** Those that aren't custom fields are left out */
    shownFields: ShownFields<FieldId>;
    readonly?: boolean;
    onchange?: (fieldId: CustomFieldId) => void;
  }

  const {object, shownFields, readonly = false, onchange}: Props = $props();

  const customFieldService = useCustomFieldService();
  const shown = $derived(shownFields.current.filter((field) => field.show).map((field) => field.fieldId).filter(isCustomFieldId));
  const empty = $derived(shownFields.empty.map((fieldId) => customFieldService.find(fieldId)).filter((field) => !!field));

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
{#if empty.length && !readonly}
  <MoreFieldsMenu fields={empty} onselect={(field) => shownFields.add(field.fieldId)} />
{/if}
