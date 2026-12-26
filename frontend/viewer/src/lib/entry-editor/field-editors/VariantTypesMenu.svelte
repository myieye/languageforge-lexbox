<script lang="ts">
  import * as DropdownMenu from '$lib/components/ui/dropdown-menu';
  import type {IVariantTypeRef} from '$lib/dotnet-types';
  import {useVariantTypes, useWritingSystemService} from '$project/data';
  import {t} from 'svelte-i18n-lingui';

  const {types, ontoggle}: {types: IVariantTypeRef[]; ontoggle: (id: string, on: boolean) => void} = $props();

  const writingSystemService = useWritingSystemService();
  const variantTypes = useVariantTypes();
  // Types can arrive with a sync while the project is open
  void variantTypes.refetch();
  const options = $derived(variantTypes.current
    .map(({id, name}) => ({id, label: writingSystemService.pickBestAlternative(name, 'analysis') || '–'}))
    .toSorted((a, b) => a.label.localeCompare(b.label)));
</script>

{#if options.length}
  <DropdownMenu.Separator />
  <DropdownMenu.Group>
    <DropdownMenu.GroupHeading>{$t`Type of variant`}</DropdownMenu.GroupHeading>
    <!-- Scrolls by itself, so "Remove" stays in sight on a phone. 5½ rows: the cut one shows that there are more -->
    <div class="max-h-44 overflow-y-auto" data-testid="variant-types">
    {#each options as {id, label} (id)}
      <DropdownMenu.CheckboxItem class="cursor-pointer" closeOnSelect={false}
        bind:checked={() => types.some(type => type.id === id), (on) => ontoggle(id, on)}>
        {label}
      </DropdownMenu.CheckboxItem>
    {/each}
    </div>
  </DropdownMenu.Group>
  <DropdownMenu.Separator />
{/if}
