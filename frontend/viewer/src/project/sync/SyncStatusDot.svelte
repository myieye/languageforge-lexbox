<script lang="ts">
  import {SyncStatus} from '$lib/dotnet-types/generated-types/LexCore/Sync/SyncStatus';
  import {cn} from '$lib/utils';

  const {syncStatus, unsent, label}: {
    /** undefined until the first sync has a result */
    syncStatus?: SyncStatus;
    /** undefined while unknown */
    unsent?: number;
    /** What the dot says, for places without text beside it that does */
    label?: string;
  } = $props();

  const color = $derived.by(() => {
    if (!syncStatus || syncStatus === SyncStatus.NoServer) return 'bg-muted-foreground';
    if (syncStatus !== SyncStatus.Success) return 'bg-red-500';
    if (unsent === undefined) return 'bg-muted-foreground';
    return unsent ? 'bg-amber-500' : 'bg-green-500';
  });
</script>

<span class={cn('size-2 shrink-0 rounded-full', color)} title={label}>
  {#if label}<span class="sr-only">{label}</span>{/if}
</span>
