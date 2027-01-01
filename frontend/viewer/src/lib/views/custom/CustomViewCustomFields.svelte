<script lang="ts">
  import {Reorderer, ReordererItemList, ReordererTrigger} from '$lib/components/reorderer';
  import * as Checkbox from '$lib/components/ui/checkbox';
  import * as DropdownMenu from '$lib/components/ui/dropdown-menu';
  import type {IViewField} from '$lib/dotnet-types';
  import type {EntityType} from '$lib/views/entity-config';
  import {useCustomFieldService} from '$project/data';
  import {untrack} from 'svelte';
  import {t} from 'svelte-i18n-lingui';
  import {fieldHint, type CustomField} from '../custom-fields';
  import ReadOnlyToggle from './ReadOnlyToggle.svelte';
  import {moveTicked, rowsInOrder, tickedInOrder} from './custom-field-order';

  interface Props {
    entityType: EntityType;
    /** All of the view's fields of this entity. Those of custom fields are in the view's order */
    items: IViewField[];
  }

  let {entityType, items = $bindable()}: Props = $props();

  const customFieldService = useCustomFieldService();
  const fields = $derived(customFieldService.current.filter((field) => field.entity === entityType));
  const onlyInFieldWorks = $derived(customFieldService.onlyInFieldWorks(entityType));

  // Ticking a field must not move it away from the pointer, so the ticked ones are only on top when the form opens
  let order = $state.raw(untrack(() => items.map((item) => item.fieldId)));
  const rows = $derived(rowsInOrder(fields, order));
  const ticked = $derived(rows.filter(isTicked).map((row) => row.fieldId));
  let announcement = $state('');

  function isTicked(field: CustomField): boolean {
    return items.some((item) => item.fieldId === field.fieldId);
  }

  function toggle(field: CustomField, checked: boolean) {
    order = rows.map((row) => row.fieldId);
    items = tickedInOrder(items, rows, (row) => (row === field ? checked : isTicked(row)));
  }

  function label(fieldId: string): string {
    return customFieldService.find(fieldId)?.label ?? '';
  }

  // Ids, because the reorderer hands back proxies of objects
  function move(newTicked: string[], to: number) {
    const newRows = moveTicked(rows, newTicked);
    order = newRows.map((row) => row.fieldId);
    items = tickedInOrder(items, newRows, isTicked);
    announcement = $t`${label(newTicked[to])} moved to position ${to + 1} of ${newTicked.length}`;
  }

  function hint(field: CustomField): string | undefined {
    if (!field.valuesAreSynced) return $t`Shows here after the next sync with FieldWorks Classic`;
    return fieldHint(field, fields);
  }
</script>

{#if fields.length || onlyInFieldWorks.length}
  <div class="border-t mt-2 pt-3 max-md:pb-3">
    <div class="pb-1 md:pb-3 text-xs font-medium text-muted-foreground">{$t`Custom fields`}</div>
    <Checkbox.Group>
      {#each rows as field (field.fieldId)}
        <!-- The project's own words, so not translated -->
        <div class="flex items-center gap-2 min-w-0">
          <div class="min-w-0 flex-1" dir="auto">
            <Checkbox.Item
              id={`field-${entityType}-${field.fieldId}`}
              checked={isTicked(field)}
              disabled={!field.valuesAreSynced}
              onCheckedChange={(checked) => toggle(field, !!checked)}
              label={field.label}
              wrap
              hint={hint(field)}
            />
          </div>
          {#if isTicked(field)}
            <ReadOnlyToggle fieldId={field.fieldId} label={field.label} bind:items />
            <Reorderer
              direction="vertical"
              item={field.fieldId}
              items={ticked}
              getDisplayName={label}
              onchange={(newTicked, _from, to) => move(newTicked, to)}
            >
              <DropdownMenu.Root>
                <ReordererTrigger aria-label={$t`Move ${field.label}`} />
                <DropdownMenu.Content>
                  <ReordererItemList />
                </DropdownMenu.Content>
              </DropdownMenu.Root>
            </Reorderer>
          {/if}
        </div>
      {/each}
    </Checkbox.Group>
    {#if onlyInFieldWorks.length}
      <p class="mt-2 text-xs text-muted-foreground">
        {$t`Only in FieldWorks Classic: ${onlyInFieldWorks.join(', ')}`}
      </p>
    {/if}
    <span class="sr-only" aria-live="polite">{announcement}</span>
  </div>
{/if}
