<script lang="ts">
  import {t} from 'svelte-i18n-lingui';
  import {navigate} from 'svelte-routing';
  import {Button} from '$lib/components/ui/button';
  import {Icon} from '$lib/components/ui/icon';
  import DevContent from '$lib/layout/DevContent.svelte';
  import {useProjectContext} from '$project/project-context.svelte';
  import {confirmLeave} from '$lib/utils/leave-guard';

  const projectContext = useProjectContext();
  const {onUploadClick}: {onUploadClick: () => void} = $props();

  async function goHome() {
    if (await confirmLeave()) navigate('/');
  }
</script>

<div class="flex flex-col items-center gap-3 py-2 text-center">
  <Icon icon="i-mdi-cloud-off-outline" class="size-10 text-muted-foreground" />
  <h4 class="text-lg font-medium">{$t`This project isn't on Lexbox`}</h4>
  <p class="max-w-md text-muted-foreground">
    {$t`Your changes are saved on this device, but they can't be synced through Lexbox.`}
  </p>
  <!-- In Paratext the project is chosen in Paratext -->
  {#if !projectContext.inParatext}
    <p class="max-w-md text-muted-foreground">
      {$t`To work with others through Lexbox, go to the home screen and download a project from Lexbox. What you did in this project won't be copied to it.`}
    </p>
    <Button variant="outline" onclick={goHome}>{$t`Go to home screen`}</Button>
  {/if}
  <DevContent>
    <Button variant="outline" size="sm" icon="i-mdi-cloud-upload-outline" onclick={onUploadClick}>
      Upload to Lexbox...
    </Button>
  </DevContent>
</div>
