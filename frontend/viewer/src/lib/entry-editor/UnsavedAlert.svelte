<script lang="ts">
  import * as Alert from '$lib/components/ui/alert';
  import {Icon} from '$lib/components/ui/icon';
  import {t} from 'svelte-i18n-lingui';
  import {useEntryAutosave} from './entry-autosave.svelte';

  const autosave = useEntryAutosave();
</script>

{#if autosave.interrupted}
  <div class="mb-2 px-2">
    <Alert.Root variant="destructive">
      <Icon icon="i-mdi-alert-circle" />
      <Alert.Description>
        {$t`Not saved yet: your last changes will be saved when the connection is back. Don't close this page until then.`}
      </Alert.Description>
    </Alert.Root>
  </div>
{/if}
