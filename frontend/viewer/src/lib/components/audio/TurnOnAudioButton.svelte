<script lang="ts">
  import {Button} from '$lib/components/ui/button';
  import {useDialogsService} from '$lib/services/dialogs-service';
  import {useAudioSetupService} from '$project/data/audio-setup-service.svelte';
  import {useProjectContext} from '$project/project-context.svelte';
  import {t} from 'svelte-i18n-lingui';

  let {onClose}: {onClose?: () => void} = $props();
  const audioSetup = useAudioSetupService();
  const dialogsService = useDialogsService();
  const projectContext = useProjectContext();
</script>

{#if audioSetup.isOn !== undefined && audioSetup.missing.length}
  <Button
    variant="outline"
    size="sm"
    class="h-auto min-h-9 w-full whitespace-normal"
    icon="i-mdi-microphone-plus"
    onclick={() => {
      onClose?.();
      void dialogsService.turnOnAudio();
    }}
  >
    {audioSetup.isOn ? $t`Add audio for another language` : $t`Turn on audio`}
  </Button>
{:else if audioSetup.isOn === false && !audioSetup.canTurnOn && projectContext.features.write && projectContext.features.audio}
  <p class="text-sm text-muted-foreground">
    {$t`Audio isn't turned on for this project. Ask a project manager to turn it on.`}
  </p>
{/if}
