<script lang="ts">
  import NewEntryDialog from '$lib/entry-editor/NewEntryDialog.svelte';
  import DeleteDialog from '$lib/entry-editor/DeleteDialog.svelte';
  import FieldAudioDialog from '$lib/components/audio/FieldAudioDialog.svelte';
  import ManageCustomViewsDialog from '$lib/views/custom/ManageCustomViewsDialog.svelte';
  import TurnOnAudioDialog from '$lib/components/audio/TurnOnAudioDialog.svelte';
  import {useDialogsService} from '$lib/services/dialogs-service';
  import {useProjectContext} from '$project/project-context.svelte';
  const projectContext = useProjectContext();
  const dialogsService = useDialogsService();
  let deleteDialog = $state<DeleteDialog>();
  $effect(() => {
    dialogsService.invokeDeleteDialog = deleteDialog?.prompt;
  })

  let fieldAudioDialog = $state<FieldAudioDialog>();
  $effect(() => {
    dialogsService.invokeFieldAudioDialog = fieldAudioDialog?.add;
  });

  let turnOnAudioDialog = $state<TurnOnAudioDialog>();
  $effect(() => {
    dialogsService.invokeTurnOnAudio = turnOnAudioDialog?.prompt;
  });

  let manageCustomViewsOpen = $state(false);
  $effect(() => {
    dialogsService.invokeManageCustomViews = () => manageCustomViewsOpen = true;
  });
</script>

{#if projectContext.maybeApi}
  <NewEntryDialog/>
{/if}
<DeleteDialog bind:this={deleteDialog}/>
<FieldAudioDialog bind:this={fieldAudioDialog} />
<TurnOnAudioDialog bind:this={turnOnAudioDialog} />
<ManageCustomViewsDialog bind:open={manageCustomViewsOpen} />
