<script lang="ts">
  import {Icon} from '$lib/components/ui/icon';
  import * as ResponsiveMenu from '$lib/components/responsive-menu';
  import {fieldHint, type CustomField} from '$lib/views/custom-fields';
  import {tick} from 'svelte';
  import {t} from 'svelte-i18n-lingui';

  interface Props {
    /** Empty ones, which the view leaves out */
    fields: CustomField[];
    onselect: (field: CustomField) => void;
  }

  const {fields, onselect}: Props = $props();

  let trigger = $state<HTMLElement | null>(null);
  let selected = false;

  async function select(field: CustomField) {
    selected = true;
    // The button goes away with the last field
    const grid = trigger?.closest('.editor-sub-grid');
    onselect(field);
    await tick();
    const row = grid?.querySelector(`[data-field-id="${field.fieldId}"]`);
    row?.scrollIntoView({block: 'nearest'});
    row?.querySelector<HTMLElement>('[contenteditable], button')?.focus();
  }

  function onCloseAutoFocus(event: Event) {
    if (selected) event.preventDefault();
    selected = false;
  }
</script>

<!-- In a row after those of the template, or it would fill the gap of a field that isn't there -->
<div class="col-span-full" style="grid-row-start: -1">
  <ResponsiveMenu.Root>
    <ResponsiveMenu.Trigger bind:ref={trigger} size="xs" class="-ms-3 text-muted-foreground max-md:h-10">
      {$t`More fields`}
      <Icon icon="i-mdi-chevron-down" />
    </ResponsiveMenu.Trigger>
    <ResponsiveMenu.Content align="start" class="md:max-w-80" {onCloseAutoFocus}>
      <div class="flex flex-col max-h-[60dvh] overflow-y-auto">
        {#each fields as field (field.fieldId)}
          {@const hint = fieldHint(field, fields)}
          <ResponsiveMenu.Item class="h-auto min-h-10 md:min-h-8 shrink-0 whitespace-normal text-start" onSelect={() => void select(field)}>
            <!-- The project's own words, so not translated -->
            <span class="min-w-0 break-words" dir="auto">
              {field.label}
              {#if hint}<span class="block text-xs font-normal text-muted-foreground" dir="auto">{hint}</span>{/if}
            </span>
          </ResponsiveMenu.Item>
        {/each}
      </div>
    </ResponsiveMenu.Content>
  </ResponsiveMenu.Root>
</div>
