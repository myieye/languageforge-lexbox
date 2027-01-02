<script lang="ts">
  import {Icon} from '$lib/components/ui/icon';
  import * as Select from '$lib/components/ui/select';
  import type {IViewField} from '$lib/dotnet-types';
  import {t} from 'svelte-i18n-lingui';

  interface Props {
    fieldId: string;
    label: string;
    /** The view's fields, which this is one of */
    items: IViewField[];
    onchange?: () => void;
  }

  let {fieldId, label, items = $bindable(), onchange}: Props = $props();

  const readOnly = $derived(items.some((item) => item.fieldId === fieldId && item.isReadOnly));

  const choices = $derived([
    {value: 'edit', icon: 'i-mdi-pencil-outline', label: $t`Can be edited`},
    {value: 'read', icon: 'i-mdi-lock-outline', label: $t`Read-only`},
  ] as const);
  const choice = $derived(choices[readOnly ? 1 : 0]);

  function choose(value: string) {
    items = items.map((item) => (item.fieldId === fieldId ? {...item, isReadOnly: value === 'read'} : item));
    onchange?.();
  }
</script>

<Select.Root type="single" bind:value={() => choice.value, choose}>
  <Select.Trigger
    size="sm"
    class="w-40 shrink-0"
    aria-label={readOnly ? $t`${label}: read-only` : $t`${label}: can be edited`}
  >
    <span class="flex min-w-0 items-center gap-2"><Icon icon={choice.icon} class="size-4" />{choice.label}</span>
  </Select.Trigger>
  <Select.Content>
    {#each choices as {value, icon, label} (value)}
      <Select.Item {value} {label}><Icon {icon} class="size-4" />{label}</Select.Item>
    {/each}
  </Select.Content>
</Select.Root>
