<script lang="ts">
  import {resource} from 'runed';
  import {t} from 'svelte-i18n-lingui';
  import {Icon} from '$lib/components/ui/icon';
  import * as Popover from '$lib/components/ui/popover';
  import {SyncStatus} from '$lib/dotnet-types/generated-types/LexCore/Sync/SyncStatus';
  import {useProjectEventBus} from '$lib/services/event-bus';
  import {useProjectContext} from '$project/project-context.svelte';
  import NoAccessMessage from './NoAccessMessage.svelte';
  import UnsentChanges from './UnsentChanges.svelte';

  const projectContext = useProjectContext();
  let syncStatus = $state<SyncStatus>();
  let syncCount = $state(0);
  useProjectEventBus().onSync(e => {
    syncStatus = e.status;
    syncCount++;
  });
  const noAccess = $derived(syncStatus === SyncStatus.NoAccess);
  const unsent = resource([() => noAccess, () => syncCount], async ([noAccess], _prev, {signal}) => {
    const count = noAccess ? await projectContext.syncService?.countUnsentChanges() : undefined;
    // Our calls can't be cancelled, so drop the result if a newer load has started
    signal.throwIfAborted();
    return count;
  });
</script>

<span role="status" class="sr-only">{noAccess ? $t`Not syncing` : ''}</span>
{#if noAccess}
  <Popover.Root>
    <Popover.Trigger
      aria-label={$t`Not syncing`}
      class="self-center inline-flex items-center gap-1 h-7 px-2 me-1 rounded-full border border-destructive text-xs text-destructive hover:bg-accent focus-visible:ring-ring/50 focus-visible:ring-[3px] outline-none"
    >
      <Icon icon="i-mdi-cloud-off-outline" class="size-4" />
      <span class="max-sm:hidden max-w-32 truncate">{$t`Not syncing`}</span>
    </Popover.Trigger>
    <Popover.Content class="text-sm max-w-80 space-y-2" align="end">
      <NoAccessMessage serverName={projectContext.server?.displayName} />
      <UnsentChanges count={unsent.current} class="block" />
    </Popover.Content>
  </Popover.Root>
{/if}
