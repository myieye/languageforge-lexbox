<script lang="ts">
  import * as DropdownMenu from '$lib/components/ui/dropdown-menu';
  import type {IVariantTypeRef} from '$lib/dotnet-types';
  import {unspecifiedVariantTypeId, useVariantTypes, useWritingSystemService} from '$project/data';
  import {t} from 'svelte-i18n-lingui';

  // Types this project doesn't know aren't listed, but stay in `types`
  const {types, onchange}: {types: IVariantTypeRef[]; onchange: (types: IVariantTypeRef[]) => void} = $props();

  const writingSystemService = useWritingSystemService();
  const variantTypes = useVariantTypes();
  const options = $derived(variantTypes.current
    .map(({id, name}) => ({id, label: writingSystemService.pickBestAlternative(name, 'analysis') || '–'}))
    .toSorted((a, b) => a.label.localeCompare(b.label)));

  function toggle(id: string, on: boolean) {
    // "Unspecified" only stands in until there is a real type
    const others = types.filter(type => type.id !== id && !(on && type.id === unspecifiedVariantTypeId));
    onchange(on ? [...others, {id, order: Math.max(0, ...others.map(type => type.order)) + 1}] : others);
  }
</script>

{#if options.length}
  <DropdownMenu.Separator />
  <DropdownMenu.Group>
    <DropdownMenu.GroupHeading>{$t`Type of variant`}</DropdownMenu.GroupHeading>
    <!-- Scrolls by itself, with part of a row cut off, so "Remove" stays in sight on a phone -->
    <div class="max-h-42 overflow-y-auto">
    {#each options as {id, label} (id)}
      <DropdownMenu.CheckboxItem class="cursor-pointer" closeOnSelect={false}
        bind:checked={() => types.some(type => type.id === id), (on) => toggle(id, on)}>
        {label}
      </DropdownMenu.CheckboxItem>
    {/each}
    </div>
  </DropdownMenu.Group>
  <DropdownMenu.Separator />
{/if}
