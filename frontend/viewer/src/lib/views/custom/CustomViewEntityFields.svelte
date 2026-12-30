<script lang="ts" generics="T extends EntityType">
  import * as Checkbox from '$lib/components/ui/checkbox';
  import {t} from 'svelte-i18n-lingui';
  import ReadOnlyToggle from './ReadOnlyToggle.svelte';

  import {type EntityType, getEntityConfig, entityFieldIds, isBorrowedField} from '$lib/views/entity-config';
  import type {IViewField, ViewBase} from '$lib/dotnet-types';
  import {pt, tvt} from '../view-text';
  import CustomViewCustomFields from './CustomViewCustomFields.svelte';

  interface Props {
    entityType: T;
    baseView: ViewBase;
    items?: IViewField[];
    /** The entry's fields, which borrowed fields (e.g. a sense's complex forms) follow */
    entryItems?: IViewField[];
    onchange?: () => void;
  }

  let {entityType, baseView, items = $bindable<IViewField[]>([]), entryItems = [], onchange = () => {}}: Props = $props();

  const entity = $derived(getEntityConfig(entityType));
  const fieldIds = $derived(entityFieldIds(entityType));

  // Keeps ids this version doesn't know: a newer version stored them
  function toggle(fieldId: string, checked: boolean) {
    if (checked) {
      if (!items.some((item) => item.fieldId === fieldId)) {
        items = [...items, {fieldId}];
      }
    } else {
      items = items.filter((item) => item.fieldId !== fieldId);
    }
    onchange();
  }

  function isChecked(fieldId: string): boolean {
    const followed = isBorrowedField(entityType, fieldId) ? entryItems : items;
    return followed.some((item) => item.fieldId === fieldId);
  }
</script>

<div class="rounded-md border bg-muted/20 px-3 pt-3 md:pb-3">
  <div class="pb-1 md:pb-3 text-xs font-medium text-muted-foreground">
    {pt($tvt(entity.$label), baseView)}
  </div>
  <!-- If an order of the built-in fields is desired, an explicit flag should be introduced on the view. -->
  <Checkbox.Group>
    {#each fieldIds as fieldId (fieldId)}
      {@const checkboxId = `field-${entityType}-${fieldId as string}`}
      {@const field = pt($tvt(entity[fieldId].label), baseView)}
      {@const entryEntity = pt($tvt(getEntityConfig('entry').$label), baseView)}
      <div class="flex min-w-0 items-center justify-between gap-2">
        <div class="min-w-0">
          <Checkbox.Item
            id={checkboxId}
            checked={isChecked(fieldId)}
            disabled={isBorrowedField(entityType, fieldId)}
            onCheckedChange={(checked) => toggle(fieldId, !!checked)}
            label={field}
            wrap
            hint={isBorrowedField(entityType, fieldId) ? $t`Same as ${entryEntity} › ${field}` : undefined}
          />
        </div>
        {#if isChecked(fieldId) && !isBorrowedField(entityType, fieldId)}
          <ReadOnlyToggle {fieldId} label={field} bind:items {onchange} />
        {/if}
      </div>
    {/each}
  </Checkbox.Group>
  <CustomViewCustomFields {entityType} bind:items />
</div>
