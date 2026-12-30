<script lang="ts">
  import * as Select from '$lib/components/ui/select';
  import {useWritingSystemService, type WritingSystemSelection} from '$project/data';
  import {t} from 'svelte-i18n-lingui';

  const wsService = useWritingSystemService();

  /** Undefined means all of them. */
  let {value = $bindable(), wsType}: { value: string[] | undefined, wsType: WritingSystemSelection } = $props();
  const writingSystems = $derived(wsService.pickWritingSystems(wsType));
  const selected = $derived(value ?? writingSystems.map(ws => ws.wsId));
  function select(wsIds: string[]) {
    value = wsIds.length === writingSystems.length ? undefined : wsIds;
  }
</script>
<Select.Root type="multiple" bind:value={() => selected, select}>
  <Select.Trigger multiple class="flex-1 min-w-fit max-w-full">
    {#if selected.length === 0}
      <span class="text-muted-foreground">{$t`Writing System`}</span>
    {:else if selected.length === writingSystems.length}
      <span class="text-muted-foreground">
        {$t`Any Ws`}
      </span>
    {:else}
      {writingSystems.filter(w => selected.includes(w.wsId)).map(w => w.abbreviation).join(', ')}
    {/if}
  </Select.Trigger>
  <Select.Content>
    <Select.Group>
      <Select.GroupHeading>{$t`Writing Systems`}</Select.GroupHeading>
      {#each writingSystems as ws (ws.wsId + ws.type)}
        <Select.Item value={ws.wsId}>
          {ws.abbreviation} ({ws.wsId})
        </Select.Item>
      {/each}
    </Select.Group>
  </Select.Content>
</Select.Root>
