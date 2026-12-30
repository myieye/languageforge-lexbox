<script lang="ts" module>
  import {msg} from 'svelte-i18n-lingui';
  import type {IconClass} from '$lib/icon-class';
  import {isEmptyOp, TEXT_OPS, type Op} from './field-filter';

  export const ops: {label: string, value: Op, icon: IconClass}[] = [
    {label: msg`Starts with`, value: 'starts-with', icon: 'i-mdi-contain-start'},
    {label: msg`Contains`, value: 'contains', icon: 'i-mdi-contain'},
    {label: msg`Ends with`, value: 'ends-with', icon: 'i-mdi-contain-end'},
    {label: msg`Equals`, value: 'equals', icon: 'i-mdi-equal'},
    {label: msg`Not equal`, value: 'not-equals', icon: 'i-mdi-not-equal-variant'},
    {label: msg`Is empty`, value: 'empty', icon: 'i-mdi-circle-outline'},
    {label: msg`Is not empty`, value: 'not-empty', icon: 'i-mdi-circle'},
  ];
</script>

<script lang="ts">
  import * as Select from '$lib/components/ui/select';
  import {Icon} from '$lib/components/ui/icon';
  import {t} from 'svelte-i18n-lingui';
  let {value = $bindable(), offered = TEXT_OPS}: {value: Op, offered?: readonly Op[]} = $props();
  const selected = $derived(ops.find(o => o.value === value));
</script>

<Select.Root type="single" bind:value>
  <Select.Trigger class={isEmptyOp(value) ? 'flex-1' : 'w-13'} downIcon={null} aria-label={selected && $t(selected.label)}>
    <Icon icon={selected?.icon ?? 'i-mdi-close'}/>
    {#if selected && isEmptyOp(value)}
      <span class="flex-1 text-start">{$t(selected.label)}</span>
    {/if}
  </Select.Trigger>
  <Select.Content>
    <Select.Group>
      <Select.GroupHeading>{$t`Filter By`}</Select.GroupHeading>
      {#each ops.filter(op => offered.includes(op.value)) as op (op.value)}
        <Select.Item value={op.value}>
          <Icon icon={op.icon} class="mr-2"/>
          {$t(op.label)}
        </Select.Item>
      {/each}
    </Select.Group>
  </Select.Content>
</Select.Root>
