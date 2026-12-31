<script lang="ts">
  import {t} from 'svelte-i18n-lingui';
  import type {ComponentProps} from 'svelte';
  import {Button} from '$lib/components/ui/button';
  import type {IEntry} from '$lib/dotnet-types';
  import {useHistoryService} from '$lib/services/history-service';
  import {sayRestored, useReportLeftOut} from './report-left-out';

  /** Restores a meaning or an example that was deleted from a word */
  let {partId, name, describedby, onrestored, restoring = $bindable(false), ...rest}: {
    partId: string;
    name: string;
    describedby?: string;
    onrestored: (entry: IEntry) => void;
    restoring?: boolean;
  } & Pick<ComponentProps<typeof Button>, 'size' | 'class'> = $props();

  const historyService = useHistoryService();
  const reportLeftOut = useReportLeftOut();

  async function restore() {
    restoring = true;
    try {
      const {entry, leftOut} = await historyService.restorePart(partId);
      reportLeftOut(leftOut);
      sayRestored(name);
      onrestored(entry);
    } finally {
      restoring = false;
    }
  }
</script>

<Button variant="secondary" icon="i-mdi-restore" loading={restoring} onclick={restore}
        aria-label={`${$t`Restore`}: ${name}`} aria-describedby={describedby} {...rest}>
  {$t`Restore`}
</Button>
