<script lang="ts" module>
  import {msg} from 'svelte-i18n-lingui';

  const missingOptions = [
    { id: 'semanticDomains', label: msg`Semantic domain` },
    { id: 'partOfSpeech', label: msg`Part of speech` },
    { id: 'publication', label: msg`Publication` },
    { id: 'senses', label: msg`Senses` },
    { id: 'examples', label: msg`Example sentences` },
    { id: 'translations', label: msg`Example translations` },
  ]

  export type MissingOption = typeof missingOptions[number];
</script>

<script lang="ts">
  import * as Select from '$lib/components/ui/select';
  import {t} from 'svelte-i18n-lingui';

  let {value = $bindable()}: { value: MissingOption | null } = $props();

</script>
<Select.Root type="single" value={value?.id} onValueChange={(newId) => value = missingOptions.find(f => f.id === newId) ?? null}>
  <Select.Trigger class="w-full" onClear={() => value = null}>
    {value?.label ? $t`Missing: ${$t(value.label)}` : $t`Entries missing...`}
  </Select.Trigger>
  <Select.Content>
    {#each missingOptions as option (option.id)}
      <Select.Item value={option.id} label={$t(option.label)}>
        {$t(option.label)}
      </Select.Item>
    {/each}
  </Select.Content>
</Select.Root>
