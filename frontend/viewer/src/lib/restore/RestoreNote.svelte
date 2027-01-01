<script lang="ts">
  import {t} from 'svelte-i18n-lingui';
  import {cn} from '$lib/utils';
  import {pt} from '$lib/views/view-text';
  import {useViewService} from '$lib/views/view-service.svelte';

  let {id, part, recreates = false, class: className}: {
    id?: string;
    /** Given for a meaning or an example */
    part?: {deletionSynced: boolean, wordDeleted: boolean};
    /** The project is a FieldWorks project, where only what FieldWorks Lite shows can be added again */
    recreates?: boolean;
    class?: string;
  } = $props();

  const viewService = useViewService();
</script>

<!-- In a synced project, only once the deletion has left this device: until then FieldWorks can't have it -->
<p {id} class={cn('text-sm', className)}>
  {#if part}
    {#if part.wordDeleted}{pt($t`The entry was deleted too, so it comes back as well.`, $t`The word was deleted too, so it comes back as well.`, viewService.currentView)}{/if}
    {#if part.deletionSynced}{$t`If this project syncs with FieldWorks Classic, information that only exists there may be gone.`}{/if}
  {:else if recreates}
    {$t`Restore adds what FieldWorks Lite shows, except allomorphs. Information that only exists in FieldWorks Classic, such as pronunciations, the creation date and links from texts, can't come back.`}
  {:else}
    {$t`If this project syncs with FieldWorks Classic, information that only exists there, such as pronunciations, allomorphs and links from texts, may be gone.`}
  {/if}
</p>
