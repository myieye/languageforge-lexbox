<script lang="ts">
  import * as Editor from '$lib/components/editor';
  import {MultiWsInput} from '$lib/components/field-editors';
  import type {IMultiString} from '$lib/dotnet-types';
  import {entityConfig} from '$lib/views/entity-config';
  import {useViewService} from '$lib/views/view-service.svelte';
  import {tvt} from '$lib/views/view-text';
  import {useWritingSystemService} from '$project/data';

  interface Props {
    value: IMultiString;
    readonly?: boolean;
    onchange?: () => void;
    class?: string;
  }

  let {value = $bindable(), readonly = false, onchange, class: className}: Props = $props();

  const writingSystemService = useWritingSystemService();
  const viewService = useViewService();
</script>

<Editor.Field.Root fieldId="citationForm" class={className}>
  <Editor.Field.Title name={$tvt(entityConfig.entry.citationForm.label)} helpId={entityConfig.entry.citationForm.helpId} />
  <Editor.Field.Body subGrid>
    <MultiWsInput
        {onchange}
        bind:value
        {readonly}
        writingSystems={writingSystemService.viewVernacular(viewService.currentView)} />
  </Editor.Field.Body>
</Editor.Field.Root>
