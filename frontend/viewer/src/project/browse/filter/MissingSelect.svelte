<script lang="ts" module>
  import {msg} from 'svelte-i18n-lingui';
  import {vt} from '$lib/views/view-text';

  const missingOptions = [
    { id: 'semanticDomains', label: msg`Semantic domain` },
    { id: 'partOfSpeech', label: vt(msg`Grammatical info.`, msg`Part of speech`) },
    { id: 'publication', label: msg`Publication` },
    { id: 'senses', label: vt(msg`Senses`, msg`Meanings`) },
    { id: 'examples', label: msg`Example sentences` },
    { id: 'translations', label: msg`Example translations` },
  ]

  export type MissingOption = typeof missingOptions[number];
</script>

<script lang="ts">
  import * as Select from '$lib/components/ui/select';
  import {useViewService} from '$lib/views/view-service.svelte';
  import {pt, tvt} from '$lib/views/view-text';
  import {t} from 'svelte-i18n-lingui';

  const viewService = useViewService();
  let {value = $bindable()}: { value: MissingOption | null } = $props();
  const options = $derived(missingOptions.map(({id, label}) => ({id, label: pt($tvt(label), viewService.currentView)})));
  const selected = $derived(options.find(({id}) => id === value?.id));
</script>
<Select.Root type="single" value={value?.id} onValueChange={(newId) => value = missingOptions.find(f => f.id === newId) ?? null}>
  <Select.Trigger class="w-full" onClear={() => value = null}>
    {selected ? $t`Missing: ${selected.label}` : pt($t`Entries missing...`, $t`Words missing...`, viewService.currentView)}
  </Select.Trigger>
  <Select.Content>
    {#each options as option (option.id)}
      <Select.Item value={option.id} label={option.label}>
        {option.label}
      </Select.Item>
    {/each}
  </Select.Content>
</Select.Root>
