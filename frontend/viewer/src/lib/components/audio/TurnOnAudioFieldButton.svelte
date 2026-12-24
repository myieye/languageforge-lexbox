<script lang="ts">
  import {Button} from '$lib/components/ui/button';
  import {useDialogsService} from '$lib/services/dialogs-service';
  import {useViewService} from '$lib/views/view-service.svelte';
  import {useAudioSetupService} from '$project/data/audio-setup-service.svelte';
  import {t} from 'svelte-i18n-lingui';

  const audioSetup = useAudioSetupService();
  const dialogsService = useDialogsService();
  const viewService = useViewService();
  // A view with its own languages wouldn't show the new row
  const show = $derived(
    audioSetup.isOn === false && !viewService.currentView.vernacular && audioSetup.missing.length > 0,
  );

  let anchor = $state<HTMLElement>();

  async function turnOn() {
    // This button is gone by then, so hand its focus to the row that replaces it
    const field = anchor?.parentElement;
    if (await dialogsService.turnOnAudio()) field?.querySelector<HTMLElement>('[data-add-audio]')?.focus();
  }
</script>

<div bind:this={anchor} class="col-span-full empty:hidden">
  {#if show}
    <Button variant="ghost" size="sm" icon="i-mdi-microphone-plus" iconProps={{class: 'size-5'}} onclick={turnOn}>
      {$t`Add audio`}
    </Button>
  {/if}
</div>
