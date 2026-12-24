<script lang="ts">
  import type {Snippet} from 'svelte';

  /** Takes the place of a section's rows: one sentence and one thing to do */
  const {message, children}: {message: string; children?: Snippet} = $props();
</script>

<div class="mb-2 flex min-h-34 flex-col items-center justify-center gap-3 rounded border p-4 text-center">
  <p>{message}</p>
  {@render children?.()}
</div>
