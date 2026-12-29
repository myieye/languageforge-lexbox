<script lang="ts">
  import * as Select from '$lib/components/ui/select';
  import {t} from 'svelte-i18n-lingui';
  import {pt, tvt} from '$lib/views/view-text';
  import {useViewService} from '$lib/views/view-service.svelte';
  import {entityConfig, type EntityType} from '$lib/views/entity-config';
  import {useCustomFieldService} from '$project/data';
  import type {CustomFieldId} from '$lib/views/custom-fields';
  import type {FilterField} from '../list-query';

  let {value = $bindable()}: { value: FilterField | CustomFieldId } = $props();

  const viewService = useViewService();
  const customFieldService = useCustomFieldService();
  const view = $derived(viewService.currentView);
  const fields: { id: FilterField, label: string }[] = $derived([
    { id: 'lexemeForm', label: pt($tvt(entityConfig.entry.lexemeForm.label), view) },
    { id: 'citationForm', label: pt($tvt(entityConfig.entry.citationForm.label), view) },
    { id: 'senses.gloss', label: $t(entityConfig.sense.gloss.label) },
  ]);
  function customFields(entity: EntityType): { id: CustomFieldId, label: string }[] {
    const ofEntity = customFieldService.searchable.filter(field => field.entity === entity);
    return ofEntity.map(({fieldId, label, name}) => ({
      id: fieldId,
      label: ofEntity.filter(other => other.label === label).length > 1 ? `${label} (${name})` : label,
    }));
  }
  const groups: { id: string, heading: string, fields: { id: FilterField | CustomFieldId, label: string }[] }[] = $derived([
    { id: 'built-in', heading: $t`Field`, fields },
    { id: 'entry', heading: pt($t`Custom fields of entries`, $t`Custom fields of words`, view), fields: customFields('entry') },
    { id: 'sense', heading: pt($t`Custom fields of senses`, $t`Custom fields of meanings`, view), fields: customFields('sense') },
    { id: 'example', heading: $t`Custom fields of examples`, fields: customFields('example') },
  ]);
  const selectedLabel = $derived(groups.flatMap(group => group.fields).find(f => f.id === value)?.label);
</script>

<Select.Root type="single" bind:value>
  <Select.Trigger class="flex-1 min-w-0" aria-label="{$t`Field`}: {selectedLabel}">
    <bdi class="truncate">{selectedLabel}</bdi>
  </Select.Trigger>
  <Select.Content>
    {#each groups.filter(group => group.fields.length) as group (group.id)}
      <Select.Group>
        <Select.GroupHeading>{group.heading}</Select.GroupHeading>
        {#each group.fields as field (field.id)}
          <Select.Item value={field.id} label={field.label}>
            {field.label}
          </Select.Item>
        {/each}
      </Select.Group>
    {/each}
  </Select.Content>
</Select.Root>
