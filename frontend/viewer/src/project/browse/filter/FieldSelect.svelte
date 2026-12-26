<script lang="ts">
  import * as Select from '$lib/components/ui/select';
  import {t} from 'svelte-i18n-lingui';
  import {pt, tvt} from '$lib/views/view-text';
  import {useViewService} from '$lib/views/view-service.svelte';
  import {entityConfig} from '$lib/views/entity-config';
  import type {FilterField} from '../list-query';

  let {value = $bindable()}: { value: FilterField } = $props();

  const viewService = useViewService();
  const fields: { id: FilterField, label: string }[] = $derived([
    { id: 'lexemeForm', label: pt($tvt(entityConfig.entry.lexemeForm.label), viewService.currentView) },
    { id: 'citationForm', label: pt($tvt(entityConfig.entry.citationForm.label), viewService.currentView) },
    { id: 'senses.gloss', label: $t(entityConfig.sense.gloss.label) },
  ]);
</script>

<Select.Root type="single" bind:value>
  <Select.Trigger class="flex-1">
    {fields.find(f => f.id === value)?.label}
  </Select.Trigger>
  <Select.Content>
    <Select.Group>
      <Select.GroupHeading>{$t`Field`}</Select.GroupHeading>
      {#each fields as field (field.id)}
        <Select.Item value={field.id} label={field.label}>
          {field.label}
        </Select.Item>
      {/each}
    </Select.Group>
  </Select.Content>
</Select.Root>
