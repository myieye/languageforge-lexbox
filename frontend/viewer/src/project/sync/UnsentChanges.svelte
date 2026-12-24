<script lang="ts">
  import {plural, t} from 'svelte-i18n-lingui';
  import {cn} from '$lib/utils';

  const {count, class: className}: {
    /** Changes on this device that aren't known to be on the server; nothing shows while it's unknown */
    count?: number;
    class?: string;
  } = $props();
</script>

{#if count === 0}
  <span class={className}>{$t`All changes on this device have been sent.`}</span>
{:else if count}
  <span class={cn('font-medium text-foreground text-balance', className)}>
    {$plural(count, {one: "# change on this device hasn't been sent yet.", other: "# changes on this device haven't been sent yet."})}
  </span>
{/if}
