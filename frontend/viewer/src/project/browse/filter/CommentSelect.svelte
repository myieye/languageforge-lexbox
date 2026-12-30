<script lang="ts" module>
  import {msg} from 'svelte-i18n-lingui';
  import type {CommentFilter} from '../list-query';

  export const commentOptions: {id: CommentFilter, label: string}[] = [
    {id: 'any', label: msg`With comments`},
    {id: 'unread', label: msg`With unread comments`},
    {id: 'unresolved', label: msg`With unresolved comments`},
  ];
</script>

<script lang="ts">
  import * as Select from '$lib/components/ui/select';
  import {t} from 'svelte-i18n-lingui';

  let {value = $bindable(), labelledBy}: {value?: CommentFilter, labelledBy?: string} = $props();
  const triggerId = $props.id();

  const selected = $derived(commentOptions.find(o => o.id === value));
</script>

<Select.Root type="single" {value} onValueChange={(id) => value = commentOptions.find(o => o.id === id)?.id}>
  <Select.Trigger id={triggerId} class="w-full" onClear={() => value = undefined}
    aria-labelledby={labelledBy ? `${labelledBy} ${triggerId}` : undefined}>
    {#if selected}
      {$t(selected.label)}
    {:else}
      <span class="truncate text-muted-foreground">{$t`With or without comments`}</span>
    {/if}
  </Select.Trigger>
  <Select.Content>
    {#each commentOptions as option (option.id)}
      <Select.Item value={option.id} label={$t(option.label)}>
        {$t(option.label)}
      </Select.Item>
    {/each}
  </Select.Content>
</Select.Root>
