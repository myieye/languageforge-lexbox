<script lang="ts">
  import {pt} from '$lib/views/view-text';
  import {useViewService} from '$lib/views/view-service.svelte';
  import {useProjectContext} from '$project/project-context.svelte';
  import {resource} from 'runed';
  import {t} from 'svelte-i18n-lingui';

  /** Beside the button that undoes a merge, once FieldWorks can have that merge */
  const {id, mergedId}: {
    id?: string;
    /** The word that was merged into another one */
    mergedId: string;
  } = $props();

  const project = useProjectContext();
  const viewService = useViewService();
  const mayBeInFieldWorks = resource([() => mergedId, () => project.projectData?.fwProjectId],
    ([mergedId, fwProjectId]) => fwProjectId ? project.api.isMergeSynced(mergedId) : Promise.resolve(false));
</script>

{#if mayBeInFieldWorks.current}
  <p {id} class="text-sm">
    {pt($t`FieldWorks Classic may have this merge already. After an undo, information that only exists there stays with the other entry, such as pronunciations, allomorphs and links from texts. If both entries had a number, a date or an item of a list in the same field, one of them can't come back.`, $t`FieldWorks Classic may have this merge already. After an undo, information that only exists there stays with the other word, such as pronunciations, allomorphs and links from texts. If both words had a number, a date or an item of a list in the same field, one of them can't come back.`, viewService.currentView)}
    {pt($t`If two senses were joined, reversal entries also keep the other sense. You can unlink it in FieldWorks Classic.`, $t`If two meanings were joined, reversal entries also keep the other meaning. You can unlink it in FieldWorks Classic.`, viewService.currentView)}
  </p>
{/if}
