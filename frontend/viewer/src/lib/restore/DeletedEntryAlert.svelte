<script lang="ts">
  import {t} from 'svelte-i18n-lingui';
  import * as Alert from '$lib/components/ui/alert';
  import {Button} from '$lib/components/ui/button';
  import {Icon} from '$lib/components/ui/icon';
  import {useFeatures} from '$lib/services/feature-service';
  import {useViewService} from '$lib/views/view-service.svelte';
  import {pt} from '$lib/views/view-text';
  import RestoreNote from './RestoreNote.svelte';

  let {deletionSynced = false, restore}: {
    deletionSynced?: boolean;
    restore: () => Promise<void>;
  } = $props();

  const features = useFeatures();
  const viewService = useViewService();
  const entity = $derived(pt($t`entry`, $t`word`, viewService.currentView));
  const noteId = $props.id();
  let restoring = $state(false);

  async function onRestore() {
    restoring = true;
    try {
      await restore();
    } finally {
      restoring = false;
    }
  }
</script>

<Alert.Root variant="destructive">
  <Alert.Description>
    <div class="flex w-full justify-between items-center gap-2">
      <span class="inline-flex gap-2">
        <Icon icon="i-mdi-alert-circle" class="size-5" />
        {$t`This ${entity} was deleted`}
      </span>
      {#if features.write}
        <Button size="sm" variant="secondary" loading={restoring} onclick={onRestore}
                aria-describedby={deletionSynced ? noteId : undefined}>
          {$t`Restore`}
        </Button>
      {/if}
    </div>
    {#if deletionSynced && features.write}
      <RestoreNote id={noteId} />
    {/if}
  </Alert.Description>
</Alert.Root>
