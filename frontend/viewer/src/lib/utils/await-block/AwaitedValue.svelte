<script lang="ts">
  const {value}: {value: Promise<{text: string}>} = $props();
</script>

{#await value then { text }}
  {text}
{/await}
