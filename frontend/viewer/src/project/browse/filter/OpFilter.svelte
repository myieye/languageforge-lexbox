<script lang="ts" module>
  import {msg} from 'svelte-i18n-lingui';
  import type {IconClass} from '$lib/icon-class';
  import type {Op} from './field-filter';

  export const ops: {label: string, value: Op, icon: IconClass}[] = [
    {label: msg`Starts with`, value: 'starts-with', icon: 'i-mdi-contain-start'},
    {label: msg`Contains`, value: 'contains', icon: 'i-mdi-contain'},
    {label: msg`Ends with`, value: 'ends-with', icon: 'i-mdi-contain-end'},
    {label: msg`Equals`, value: 'equals', icon: 'i-mdi-equal'},
    {label: msg`Not equal`, value: 'not-equals', icon: 'i-mdi-not-equal-variant'},
  ];
</script>

<script lang="ts">
  import * as Select from '$lib/components/ui/select';
  import {Icon} from '$lib/components/ui/icon';
  import {t} from 'svelte-i18n-lingui';
  let {value = $bindable()}: {value: Op} = $props();
</script>

<Select.Root type="single" bind:value>
  <Select.Trigger class="w-13" downIcon={null}>
    <Icon icon={ops.find(o => o.value === value)?.icon ?? 'i-mdi-close'}/>
  </Select.Trigger>
  <Select.Content>
    <Select.Group>
      <Select.GroupHeading>{$t`Filter by`}</Select.GroupHeading>
      {#each ops as op (op.value)}
        <Select.Item value={op.value}>
          <Icon icon={op.icon} class="mr-2"/>
          {$t(op.label)}
        </Select.Item>
      {/each}
    </Select.Group>
  </Select.Content>
</Select.Root>
