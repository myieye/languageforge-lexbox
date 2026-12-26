<script lang="ts" module>
  import {msg} from 'svelte-i18n-lingui';
  import type {MissingOption} from '../list-query';

  export const missingOptions: { id: MissingOption, label: string }[] = [
    { id: 'semanticDomains', label: msg`Semantic domain` },
    { id: 'partOfSpeech', label: msg`Part of speech` },
    { id: 'publication', label: msg`Publication` },
    { id: 'senses', label: msg`Senses` },
    { id: 'examples', label: msg`Example sentences` },
    { id: 'translations', label: msg`Example translations` },
    { id: 'pictures', label: msg`Pictures` },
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
    {selected ? $t`Missing: ${$t(selected.label)}` : $t`Entries missing...`}
  </Select.Trigger>
  <Select.Content>
    {#each missingOptions as option (option.id)}
      <Select.Item value={option.id} label={$t(option.label)}>
        {$t(option.label)}
      </Select.Item>
    {/each}
  </Select.Content>
</Select.Root>
