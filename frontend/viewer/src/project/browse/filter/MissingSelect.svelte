<script lang="ts" module>
  import {msg} from 'svelte-i18n-lingui';
  import {vt, type ViewText} from '$lib/views/view-text';
  import type {MissingOption} from '../list-query';

  export const missingOptions: { id: MissingOption, label: ViewText }[] = [
    { id: 'semanticDomains', label: msg`Semantic domain` },
    { id: 'partOfSpeech', label: vt(msg`Grammatical info.`, msg`Part of speech`) },
    { id: 'publication', label: msg`Publication` },
    { id: 'senses', label: vt(msg`Senses`, msg`Meanings`) },
    { id: 'examples', label: msg`Example sentences` },
    { id: 'translations', label: msg`Example translations` },
    { id: 'pictures', label: msg`Pictures` },
  ];
</script>

<script lang="ts">
  import * as Select from '$lib/components/ui/select';
  import {useViewService} from '$lib/views/view-service.svelte';
  import {pt, tvt} from '$lib/views/view-text';
  import {t} from 'svelte-i18n-lingui';

  const viewService = useViewService();
  let {value = $bindable()}: { value?: MissingOption } = $props();
  const options = $derived(missingOptions.map(({id, label}) => ({id, label: pt($tvt(label), viewService.currentView)})));
  const selected = $derived(options.find(f => f.id === value));
</script>
<Select.Root type="single" {value} onValueChange={(newId) => value = missingOptions.find(f => f.id === newId)?.id}>
  <Select.Trigger class="w-full" onClear={() => value = undefined}>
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
