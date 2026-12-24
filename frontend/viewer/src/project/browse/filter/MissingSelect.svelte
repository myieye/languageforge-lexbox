<script lang="ts" module>
  import {gt} from 'svelte-i18n-lingui';
  import type {MissingOption} from '../list-query';

  const missingOptions: { id: MissingOption, label: string }[] = [
    { id: 'semanticDomains', label: gt`Semantic domain` },
    { id: 'partOfSpeech', label: gt`Part of speech` },
    { id: 'publication', label: gt`Publication` },
    { id: 'senses', label: gt`Senses` },
    { id: 'examples', label: gt`Example sentences` },
    { id: 'translations', label: gt`Example translations` },
    { id: 'pictures', label: gt`Pictures` },
  ];
</script>

<script lang="ts">
  import * as Select from '$lib/components/ui/select';
  import {t} from 'svelte-i18n-lingui';

  let {value = $bindable()}: { value?: MissingOption } = $props();
  const selected = $derived(missingOptions.find(f => f.id === value));
</script>
<Select.Root type="single" {value} onValueChange={(newId) => value = missingOptions.find(f => f.id === newId)?.id}>
  <Select.Trigger class="w-full" onClear={() => value = undefined}>
    {selected ? $t`Missing: ${selected.label}` : $t`Entries missing...`}
  </Select.Trigger>
  <Select.Content>
    {#each missingOptions as option (option.id)}
      <Select.Item value={option.id} label={option.label}>
        {option.label}
      </Select.Item>
    {/each}
  </Select.Content>
</Select.Root>
