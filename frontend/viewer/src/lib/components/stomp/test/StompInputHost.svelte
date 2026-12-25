<script lang="ts">
  import StompSafeInput from '../stomp-safe-input.svelte';

  let {onchange}: {onchange: (value: string) => void} = $props();

  let value = $state('');
  let shown = $state(true);

  export function remove() {
    shown = false;
  }
</script>

{#if shown}
  <StompSafeInput bind:value onchange={() => onchange(value)} />
{/if}
