<script lang="ts">
  import * as Select from '$lib/components/ui/select';
  import {useWritingSystemService, type WritingSystemSelection} from '$project/data';
  import {shortLabel} from '$lib/writing-system/short-label';
  import {t} from 'svelte-i18n-lingui';
  import type {Op} from './field-filter';

  const wsService = useWritingSystemService();

  /** Undefined means all of them. */
  let {value = $bindable(), wsType, op}: { value: string[] | undefined, wsType: WritingSystemSelection, op: Op } = $props();
  const writingSystems = $derived(wsService.pickWritingSystems(wsType));
  const selected = $derived(value ?? writingSystems.map(ws => ws.wsId));
  function select(wsIds: string[]) {
    value = wsIds.length === writingSystems.length ? undefined : wsIds;
  }
</script>
<Select.Root type="multiple" bind:value={() => selected, select}>
  <Select.Trigger multiple class="flex-1 min-w-fit max-w-full">
    {#if selected.length === 0}
      <span class="text-muted-foreground">{$t`Writing system`}</span>
    {:else if selected.length === writingSystems.length}
      <span class="text-muted-foreground truncate">
        {op === 'empty' ? $t`All writing systems` : $t`Any writing system`}
      </span>
    {:else}
      {writingSystems.filter(w => selected.includes(w.wsId)).map(w => shortLabel(w, writingSystems)).join(', ')}
    {/if}
  </Select.Trigger>
  <Select.Content>
    <Select.Group>
      <Select.GroupHeading>{$t`Writing systems`}</Select.GroupHeading>
      {#each writingSystems as ws (ws.wsId + ws.type)}
        <Select.Item value={ws.wsId}>
          {ws.abbreviation} ({ws.wsId})
        </Select.Item>
      {/each}
    </Select.Group>
  </Select.Content>
</Select.Root>
