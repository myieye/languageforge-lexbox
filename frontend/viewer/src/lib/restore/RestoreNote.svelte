<script lang="ts">
  import {t} from 'svelte-i18n-lingui';

  import {cn} from '$lib/utils';

  let {id, recreates = false, class: className}: {
    id?: string;
    /** The project is a FieldWorks project, where only what FieldWorks Lite shows can be added again */
    recreates?: boolean;
    class?: string;
  } = $props();
</script>

<!-- In a synced project, only once the deletion has left this device: until then FieldWorks can't have it -->
<p {id} class={cn('text-sm', className)}>
  {#if recreates}
    {$t`Restore adds what FieldWorks Lite shows. Information that only exists in FieldWorks Classic, such as pronunciations, the creation date and links from texts, can't come back.`}
  {:else}
    {$t`If this project syncs with FieldWorks Classic, information that only exists there, such as pronunciations and variants, may be gone.`}
  {/if}
</p>
