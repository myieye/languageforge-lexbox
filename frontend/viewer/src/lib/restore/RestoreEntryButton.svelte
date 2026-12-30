<script lang="ts">
  import {t} from 'svelte-i18n-lingui';
  import {navigate, useRouter} from 'svelte-routing';
  import {Button} from '$lib/components/ui/button';
  import {entryBrowseParams} from '$lib/utils/search-params';
  import {useRestoreEntry} from './use-restore-entry';

  let {entryId, headword, describedby}: {
    entryId: string;
    headword: string;
    describedby?: string;
  } = $props();

  const {base} = useRouter();
  const restoreEntry = useRestoreEntry();
  let restoring = $state(false);

  async function restore() {
    restoring = true;
    try {
      await restoreEntry(entryId);
      navigate(`${$base.uri}/browse?${entryBrowseParams(entryId)}`);
    } finally {
      restoring = false;
    }
  }
</script>

<Button variant="secondary" size="xs" icon="i-mdi-restore" loading={restoring} onclick={restore}
        aria-label={`${$t`Restore`}: ${headword}`} aria-describedby={describedby}>
  {$t`Restore`}
</Button>
