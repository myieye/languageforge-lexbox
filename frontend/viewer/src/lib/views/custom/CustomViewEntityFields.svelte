<script lang="ts" generics="T extends EntityType">
  import * as Checkbox from '$lib/components/ui/checkbox';
  import {Button} from '$lib/components/ui/button';
  import {t} from 'svelte-i18n-lingui';

  import {type EntityType, getEntityConfig, entityFieldIds, isBorrowedField} from '$lib/views/entity-config';
  import type {IViewField, ViewBase} from '$lib/dotnet-types';
  import {pt, tvt} from '../view-text';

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

  function toggleReadOnly(fieldId: string) {
    items = items.map((item) => item.fieldId === fieldId ? {...item, isReadOnly: !item.isReadOnly} : item);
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
  <!-- If view-level field ordering is desired, an explicit flag should be introduced on the view. -->
  <Checkbox.Group>
    {#each fieldIds as fieldId (fieldId)}
      {@const checkboxId = `field-${entityType}-${fieldId as string}`}
      {@const field = pt($tvt(entity[fieldId].label), baseView)}
      {@const entryEntity = pt($tvt(getEntityConfig('entry').$label), baseView)}
      {@const readOnly = items.some((item) => item.fieldId === fieldId && item.isReadOnly)}
      <div class="flex min-w-0 items-center justify-between gap-2">
        <div class="min-w-0">
        <Checkbox.Item
          id={checkboxId}
          checked={isChecked(fieldId)}
          disabled={isBorrowedField(entityType, fieldId)}
          onCheckedChange={(checked) => toggle(fieldId, !!checked)}
          label={field}
          hint={isBorrowedField(entityType, fieldId) ? $t`Same as ${entryEntity} › ${field}` : undefined}
        />
        </div>
        {#if isChecked(fieldId) && !isBorrowedField(entityType, fieldId)}
          <Button
            variant="ghost"
            size="xs"
            class={readOnly ? 'shrink-0' : 'shrink-0 text-muted-foreground'}
            icon={readOnly ? 'i-mdi-lock-outline' : 'i-mdi-pencil-outline'}
            aria-label={readOnly ? $t`${field}: read-only` : $t`${field}: can be edited`}
            onclick={() => toggleReadOnly(fieldId)}
          >
            {readOnly ? $t`Read-only` : $t`Can be edited`}
          </Button>
        {/if}
      </div>
    {/each}
  </Checkbox.Group>
</div>
