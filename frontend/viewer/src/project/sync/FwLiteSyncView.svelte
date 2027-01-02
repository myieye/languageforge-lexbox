<script lang="ts">
  import {SyncStatus} from '$lib/dotnet-types/generated-types/LexCore/Sync/SyncStatus';
  import {formatDate, FormatRelativeDate} from '$lib/components/ui/format';
  import {Icon} from '$lib/components/ui/icon';
  import LoginButton from '$lib/auth/LoginButton.svelte';
  import {Button} from '$lib/components/ui/button';
  import type {ILexboxServer} from '$lib/dotnet-types';
  import {fade} from 'svelte/transition';
  import {t, T} from 'svelte-i18n-lingui';
  import SyncArrow from './SyncArrow.svelte';
  import UnsentChanges from './UnsentChanges.svelte';
  import NoAccessMessage from './NoAccessMessage.svelte';
  import {cn} from '$lib/utils';
  import {AppNotification} from '$lib/notifications/notifications';
  import {useSyncStatusService} from '$lib/services/sync-status-service';
  import {onErrorEvent} from '$lib/errors/global-errors';
  import {resource} from 'runed';
  import type {SyncTarget} from './sync-target';
  import * as Popover from '$lib/components/ui/popover';
  import DevContent from '$lib/layout/DevContent.svelte';

  interface Props {
    /** undefined until the first sync has a result */
    syncStatus?: SyncStatus;
    server?: ILexboxServer;
    serverId?: string;
    projectCode?: string;
    /** Which sync is running, shared across the dialog so only one runs at a time */
    syncing?: SyncTarget;
    /** Bumped by the dialog after each sync; the status reloads when it changes */
    syncCount?: number;
    /** The user can't sync with FieldWorks Classic, so tell them how its changes still reach them */
    explainFieldWorksSync?: boolean;
    /** Off where the dialog already names this view, unless the heading carries the FieldWorks Classic explanation */
    showHeading?: boolean;
    onLoginStatusChange?: (status: 'logged-in' | 'logged-out') => void;
    onUploadClick?: () => void;
  }

  let {
    syncStatus,
    server,
    serverId,
    projectCode,
    syncing = $bindable(),
    syncCount = 0,
    explainFieldWorksSync = false,
    showHeading = true,
    onLoginStatusChange = () => {},
    onUploadClick,
  }: Props = $props();

  const service = useSyncStatusService();
  // Doesn't ask the server, so what's unsent also shows on a bad connection
  const local = resource(() => syncCount, async (_, _prev, {signal}) => {
    const [unsentCount, lastSyncDate] = await Promise.all([
      service.countUnsentChanges(),
      service.getLatestSyncedCommitDate(),
    ]);
    // Our calls can't be cancelled, so drop the result if a newer load has started
    signal.throwIfAborted();
    return {unsentCount, lastSyncDate};
  });
  const remote = resource(() => syncCount, async (_, _prev, {signal}) => {
    const pendingCommits = await service.getLocalStatus();
    signal.throwIfAborted();
    return pendingCommits?.remote;
  });
  // Neither should fail, so report it like any unexpected error
  $effect(() => {
    const error = local.error ?? remote.error;
    if (error) onErrorEvent(error);
  });

  let remoteToLocalCount = $derived(remote.current);
  let localToRemoteCount = $derived(local.current?.unsentCount);
  let lastLocalSyncDate = $derived(local.current?.lastSyncDate ? new Date(local.current.lastSyncDate) : undefined);
  const serverName = $derived(server?.displayName ?? serverId ?? 'unknown');
  const serverProjectUrl = $derived(`${server?.authority}/project/${encodeURIComponent(projectCode ?? '')}`);
  const heading = $derived($t`Sync your changes with other FieldWorks Lite users`);
  const cloudIcon = $derived(syncStatus === SyncStatus.Offline ? 'i-mdi-cloud-off-outline' : 'i-mdi-cloud-outline');

  // How the sync that the user started here ended. The button alone looks the same before and after it.
  let lastTry = $state<{date: Date, synced: boolean}>();
  const lastTryTime = $derived(formatDate(lastTry?.date, {dateStyle: undefined}));

  async function sync() {
    let synced = false;
    try {
      const result = await service.triggerCrdtSync();
      synced = result.isSynced;
      // Couldn't sync (offline, server unreachable, or not logged in): the backend has already published the
      // real sync status, which re-renders this view, so only give gentle feedback.
      if (!result.isSynced && syncStatus !== SyncStatus.NoAccess) AppNotification.display($t`Couldn't sync right now — your local changes are safe.`, {type: 'warning', timeout: 'short'});
    } finally {
      lastTry = {date: new Date(), synced};
      const remoteReload = remote.refetch();
      await local.refetch();
      // After a failure the server may not answer for a long time, and trying again shouldn't wait for that
      if (synced) await remoteReload;
    }
  }

  function onSyncClick() {
    syncing = 'lite';
    void sync().finally(() => {
      syncing = undefined;
    });
  }
</script>
{#snippet lastSync()}
  {#if !lastLocalSyncDate}
    <span>{$t`Never`}</span>
  {:else}
    <FormatRelativeDate date={lastLocalSyncDate} showActualDate live />
  {/if}
{/snippet}
{#snippet lastTryResult()}
  <div class="col-span-full text-center text-sm" role="status">
    {#if lastTry && syncing !== 'lite'}
      {#if lastTry.synced}
        {$t`Finished at ${lastTryTime}.`}
      {:else if syncStatus !== SyncStatus.Success}
        <!-- not once a later sync in the background has worked -->
        {$t`Tried at ${lastTryTime}. It did not work.`}
      {/if}
    {/if}
  </div>
{/snippet}
{#if explainFieldWorksSync || showHeading}
<p class="mb-4 max-md:px-10 text-sm text-muted-foreground text-center">
  {#if explainFieldWorksSync}
    <Popover.Root>
      <Popover.InfoTrigger>
        {heading}
      </Popover.InfoTrigger>
      <Popover.Content class="max-w-md text-sm">
        {$t`Some people may work on this project in FieldWorks Classic. Changes only move between FieldWorks Lite and FieldWorks Classic when someone with permission syncs them.`}
      </Popover.Content>
    </Popover.Root>
  {:else}
    {heading}
  {/if}
</p>
{/if}
<div class="text-center my-2">
  <span class="text-foreground/80">
    {#if syncStatus === SyncStatus.Success}
      <T msg="Auto syncing. Last sync: #">{@render lastSync()}</T>
    {:else}
      <T msg="Last sync: #">{@render lastSync()}</T>
    {/if}
  </span>
  <UnsentChanges count={localToRemoteCount} class="block" />
</div>
{#if syncStatus === SyncStatus.NoAccess}
<div class="border rounded p-4 flex flex-col gap-4">
  <NoAccessMessage serverName={server?.displayName} />
  <p class="text-sm">{$t`If you have more than one Lexbox account, check that you are logged in with the right one.`}</p>
  <Button
    variant="outline"
    class="self-center"
    loading={syncing === 'lite'}
    disabled={!!syncing && syncing !== 'lite'}
    onclick={onSyncClick}
    icon="i-mdi-sync">
    {$t`Try again`}
  </Button>
  {@render lastTryResult()}
</div>
{:else}
<div in:fade class="grid grid-rows-[auto] grid-cols-[1fr_auto_1fr] gap-y-4 gap-x-8">
  <!-- Status local to remote -->
  <div class="col-span-full text-center border rounded pb-0.5">
    <Button class="flex-col h-auto gap-0 text-foreground hover:text-primary text-base" variant="link" href={serverProjectUrl} target="_blank" rel="noopener">
      <Icon icon={cloudIcon}  class="size-10 -mb-0.5" />
      <span class="underline">{serverName}</span>
    </Button>
  </div>
  <!--  arrows and sync counts -->
  <div class="col-span-full text-center grid justify-center items-center"
       style="grid-template-columns: 1fr auto 1fr">
    <div>
      <!-- blank spacer-->
    </div>
    <div class="grid justify-center items-center min-h-12 gap-2" style="grid-template-columns: 1fr auto auto auto 1fr">
      <span class="text-end" class:font-bold={Number(remoteToLocalCount)} class:text-primary={Number(remoteToLocalCount)}>{remoteToLocalCount ?? '?'}</span>
      <SyncArrow dir="down" tailLength={40}  size={1.5} class={cn('translate-y-px', Number(remoteToLocalCount) && 'text-primary')} />
      <div class="flex flex-col gap-2 mx-2">
        {#if syncStatus === SyncStatus.Success || syncStatus === SyncStatus.UnknownError || (!syncStatus && server)}
          {#if syncStatus === SyncStatus.UnknownError}
            <span class="text-destructive">{$t`Sync failed`}</span>
          {:else if remoteToLocalCount === 0 && localToRemoteCount === 0}
            <span>{$t`Up to date`}</span>
          {:else if remoteToLocalCount || localToRemoteCount}
            <span>{$t`Pending`}</span>
          {/if}
          <Button
            variant="outline"
            class="border-primary text-primary hover:text-primary"
            loading={syncing === 'lite'}
            disabled={!!syncing && syncing !== 'lite'}
            onclick={onSyncClick}
            icon="i-mdi-sync"
            iconProps={{ class: 'size-5' }}>
            <!-- Both labels take space so the button doesn't resize -->
            <span class="grid">
              <span class="col-start-1 row-start-1" class:invisible={syncing === 'lite'}>{syncStatus === SyncStatus.UnknownError ? $t`Try again` : $t`Sync now`}</span>
              <span class="col-start-1 row-start-1" class:invisible={syncing !== 'lite'}>{$t`Syncing...`}</span>
            </span>
          </Button>
        {:else if syncStatus === SyncStatus.Offline}
          <span>{$t`Offline`}</span>
        {:else if syncStatus === SyncStatus.NotLoggedIn && server}
          <LoginButton
            text={$t`Log in`}
            status={{loggedIn: false, server: server}}
            statusChange={s => onLoginStatusChange(s)}/>
        {:else}
          {#if serverId || server}
            <span>{$t`Unknown server`}</span>
          {:else}
            <span>{$t`No server`}</span>
            {#if onUploadClick}
              <DevContent>
                <Button variant="outline" size="sm" icon="i-mdi-cloud-upload-outline" onclick={onUploadClick}>
                  Upload to Lexbox...
                </Button>
              </DevContent>
            {/if}
          {/if}
        {/if}
        </div>
        <SyncArrow dir="up" tailLength={40} size={1.5} class={cn('-translate-y-px', Number(localToRemoteCount) && 'text-primary')}/>
        <span class="text-start" class:font-bold={Number(localToRemoteCount)} class:text-primary={Number(localToRemoteCount)}>{localToRemoteCount ?? '?'}</span>
      </div>
      <div>
        <!-- blank spacer-->
      </div>
  </div>

  {@render lastTryResult()}

  <!--  local box-->
  <div class="text-center col-span-full border rounded py-2">
    <Icon icon="i-mdi-cellphone" class="size-10! md:i-mdi-monitor"/>
    <p>{$t`Local`}</p>
  </div>
</div>
{/if}
