<script lang="ts" module>
  import {msg} from 'svelte-i18n-lingui';
  import type {IconClass} from '$lib/icon-class';
  import type {EntityType} from '$lib/views/entity-config';
  import {vt, type ViewText} from '$lib/views/view-text';
  import {isEmptyOp, type EmptyOp, type Op, type TextOp} from './field-filter';

  const textOps: {label: string, value: TextOp, icon: IconClass}[] = [
    {label: msg`Starts with`, value: 'starts-with', icon: 'i-mdi-contain-start'},
    {label: msg`Contains`, value: 'contains', icon: 'i-mdi-contain'},
    {label: msg`Ends with`, value: 'ends-with', icon: 'i-mdi-contain-end'},
    {label: msg`Equals`, value: 'equals', icon: 'i-mdi-equal'},
    {label: msg`Not equal`, value: 'not-equals', icon: 'i-mdi-not-equal-variant'},
  ];

  // A word can have several senses and examples, so the label says that one is enough
  const emptyOps: {labels: Record<EntityType, ViewText>, value: EmptyOp, icon: IconClass}[] = [
    {
      labels: {entry: msg`Is empty`, sense: vt(msg`Is empty in a sense`, msg`Is empty in a meaning`), example: msg`Is empty in an example`},
      value: 'empty',
      icon: 'i-mdi-circle-outline',
    },
    {
      labels: {entry: msg`Is not empty`, sense: vt(msg`Is not empty in a sense`, msg`Is not empty in a meaning`), example: msg`Is not empty in an example`},
      value: 'not-empty',
      icon: 'i-mdi-circle',
    },
  ];

  export function opsFor(entity: EntityType): {label: ViewText, value: Op, icon: IconClass}[] {
    return [...textOps, ...emptyOps.map(({labels, value, icon}) => ({label: labels[entity], value, icon}))];
  }
</script>

<script lang="ts">
  import * as Select from '$lib/components/ui/select';
  import {Icon} from '$lib/components/ui/icon';
  import {useViewService} from '$lib/views/view-service.svelte';
  import {pt, tvt} from '$lib/views/view-text';
  import {t} from 'svelte-i18n-lingui';

  let {value = $bindable(), offered, entity}: {value: Op, offered: readonly Op[], entity: EntityType} = $props();
  const viewService = useViewService();
  const ops = $derived(opsFor(entity)
    .filter(op => offered.includes(op.value))
    .map(op => ({...op, label: pt($tvt(op.label), viewService.currentView)})));
  const selected = $derived(ops.find(o => o.value === value));
</script>

<Select.Root type="single" bind:value>
  <Select.Trigger class={isEmptyOp(value) ? 'flex-1' : 'w-13'} downIcon={null} aria-label={selected?.label}>
    <Icon icon={selected?.icon ?? 'i-mdi-close'}/>
    {#if selected && isEmptyOp(value)}
      <span class="flex-1 min-w-0 truncate text-start">{selected.label}</span>
    {/if}
  </Select.Trigger>
  <Select.Content>
    <Select.Group>
      <Select.GroupHeading>{$t`Filter by`}</Select.GroupHeading>
      {#each ops as op (op.value)}
        <Select.Item value={op.value}>
          <Icon icon={op.icon} class="mr-2"/>
          {op.label}
        </Select.Item>
      {/each}
    </Select.Group>
  </Select.Content>
</Select.Root>
