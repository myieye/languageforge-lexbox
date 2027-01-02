<script lang="ts">
  import { ProjectSyncStatusEnum } from '$lib/dotnet-types/generated-types/LexCore/Sync/ProjectSyncStatusEnum';
  import { Button } from '$lib/components/ui/button';
  import { Icon } from '$lib/components/ui/icon';
  import { plural, t, T } from 'svelte-i18n-lingui';
  import * as Accordion from '$lib/components/ui/accordion';
  import SyncArrow from './SyncArrow.svelte';
  import flexLogo from '$lib/assets/flex-logo.png';
  import FwLiteLogo from '$lib/components/FwLiteLogo.svelte';
  import { FormatRelativeDate } from '$lib/components/ui/format';
  import { SyncStatus } from '$lib/dotnet-types/generated-types/LexCore/Sync/SyncStatus';
  import LoginButton from '$lib/auth/LoginButton.svelte';
  import type { ILexboxServer } from '$lib/dotnet-types';
  import * as Popover from '$lib/components/ui/popover';
  import {cn} from '$lib/utils';
  import {IsMobile} from '$lib/hooks/is-mobile.svelte';
  import {AppNotification} from '$lib/notifications/notifications';
  import {onErrorEvent} from '$lib/errors/global-errors';
  import {useSyncStatusService} from '$lib/services/sync-status-service';
  import {resource, watch} from 'runed';
  import {useProjectEventBus} from '$lib/services/event-bus';
  import {delay} from '$lib/utils/time';
  import type {SyncTarget} from './sync-target';
  import NoAccessMessage from './NoAccessMessage.svelte';

  let {
    syncStatus,
    server,
    syncing = $bindable(),
    syncCount = 0,
    localSyncCount = 0,
    canSync,
    onLoginStatusChange = () => {},
    onSyncedAndUpToDate = () => {},
  }: {
    syncStatus?: SyncStatus;
    server?: ILexboxServer;
    /** Which sync is running, shared across the dialog so only one runs at a time */
    syncing?: SyncTarget;
    /** Bumped by the dialog after each sync; the status reloads when it changes */
    syncCount?: number;
    /** Bumped after each folder or Wi-Fi sync, which can bring in commits that aren't on Lexbox yet */
    localSyncCount?: number;
    canSync?: boolean;
    onLoginStatusChange?: (status: 'logged-in' | 'logged-out') => void;
    onSyncedAndUpToDate?: () => void;
  } = $props();

  const service = useSyncStatusService();
  // The status only counts commits that are already on Lexbox, so this device's go up first
  let uploading = $state(true);
  let hasUnsentChanges = $state(false);
  // Any successful Lexbox sync uploaded them. Not on syncCount: folder, Wi-Fi and failed syncs bump it too.
  useProjectEventBus().onSync(e => {
    if (e.status === SyncStatus.Success) hasUnsentChanges = false;
  });

  async function uploadDeviceChanges(): Promise<boolean> {
    let isSynced = false;
    try {
      isSynced = (await service.triggerCrdtSync()).isSynced;
    } catch (error) {
      // e.g. Lexbox refused the changes, or this version is too old to read the ones it downloaded
      onErrorEvent(error instanceof Error ? error : new Error(String(error)));
    }
    hasUnsentChanges = !isSynced && await countUnsentChanges() !== 0;
    return !hasUnsentChanges;
  }

  // undefined = unknown, which could hide unsent changes
  async function countUnsentChanges(): Promise<number | undefined> {
    try {
      return await service.countUnsentChanges();
    } catch (error) {
      console.error('Failed to count unsent changes', error);
      return undefined;
    }
  }
  let upload = startUpload();
  watch(() => localSyncCount, () => { upload = startUpload(); }, {lazy: true});

  function startUpload() {
    uploading = true;
    const upload = uploadDeviceChanges();
    void upload.finally(() => uploading = false);
    return upload;
  }

  // A Lexbox request that can take many seconds, so it only loads once this view is shown.
  // Errors (e.g. Lexbox unreachable) are expected, so they're shown inline instead of thrown.
  const remote = resource(() => ({syncCount, uploading}), async ({uploading}, _prev, {signal}) => {
    if (uploading) return undefined;
    const status = await service.getStatus();
    // Our calls can't be cancelled, so drop the result if a newer load has started
    signal.throwIfAborted();
    return status;
  });
  const remoteStatus = $derived(remote.current);

  const lastFlexSyncDate = $derived(
    remoteStatus?.lastMercurialCommitDate ? new Date(remoteStatus.lastMercurialCommitDate) : undefined,
  );
  const lastFwLiteSyncDate = $derived(
    remoteStatus?.lastCrdtCommitDate ? new Date(remoteStatus.lastCrdtCommitDate) : undefined,
  );
  let crdtToHgCount = $derived(remoteStatus?.pendingCrdtChanges ?? 0);
  // -1 if Lexbox can't tell: it can't reach the Mercurial repository, or has no copy of it yet
  let hgToCrdtUnknown = $derived((remoteStatus?.pendingMercurialChanges ?? 0) < 0);
  let hgToCrdtCount = $derived(Math.max(0, remoteStatus?.pendingMercurialChanges ?? 0));

  function countToMessage(count: number | undefined) {
    if (count === 0) return $t`No new data`;
    return $t`New data`;
  }

  let loading = $derived(remoteStatus === undefined && !remote.error);
  const notUploadedMessage = $derived($t`Changes on this device haven't been sent to Lexbox yet, so they can't be synced with FieldWorks Classic.`);

  async function sync() {
    // Otherwise the merge would run without this device's changes. The dialog blocks editing and local syncs upload
    // again, so a successful upload still covers them; a failed one is retried in case the device is back online.
    if (!await upload) upload = uploadDeviceChanges();
    if (!await upload) {
      AppNotification.display(notUploadedMessage, {type: 'warning'});
      return;
    }
    const syncPromise = service.triggerFwHeadlessSync();
    AppNotification.promise(syncPromise, {
      loading: $t`Synchronizing FieldWorks Lite and FieldWorks Classic...`,
      success: (result) => {
        const fwdataChangesText = $plural(result.syncResult?.fwdataChanges ?? 0, {one: '# change', other: '# changes'});
        const crdtChangesText = $plural(result.syncResult?.crdtChanges ?? 0, {one: '# change', other: '# changes'});
        const complete = $t`Sync complete. ${fwdataChangesText} were applied to FieldWorks Classic. ${crdtChangesText} were applied to FieldWorks Lite.`;
        const refusedMerges = result.syncResult?.refusedMerges;
        if (!refusedMerges) return complete;
        return `${complete} ${$plural(refusedMerges, {
          one: '# merge could not be made in FieldWorks Classic, so what was merged away will come back with the next sync. Check it in FieldWorks Classic before you delete it.',
          other: '# merges could not be made in FieldWorks Classic, so what was merged away will come back with the next sync. Check it in FieldWorks Classic before you delete it.',
        })}`;
      },
      // TODO: Custom component that can expand or collapse the stacktrace
    });

    try {
      await syncPromise;
    } catch (error) {
      void remote.refetch();
      throw error;
    }
    // Optimistically update status, then query it
    if (remoteStatus) remote.mutate({...remoteStatus, pendingCrdtChanges: 0, pendingMercurialChanges: 0});

    const [fresh] = await Promise.all([
      remote.refetch(),
      delay(750)
    ]);
    // undefined if the load failed or a newer one replaced it: then we can't tell, so leave the dialog open
    if (fresh?.pendingMercurialChanges === 0 && fresh?.pendingCrdtChanges === 0) {
      onSyncedAndUpToDate();
    }
  }

  function onSyncClick() {
    syncing = 'classic';
    void sync().finally(() => {
      syncing = undefined;
    });
  }
</script>

<p class="mb-4 max-md:px-10 text-sm text-muted-foreground text-center">
  <Popover.Root>
    <Popover.InfoTrigger>
      {$t`Sync FieldWorks Lite and FieldWorks Classic`}
    </Popover.InfoTrigger>
    <Popover.Content class="max-w-md text-sm">
      <div class="text-sm space-y-2">
        <p>
          {$t`This will synchronize the FieldWorks Lite and FieldWorks Classic copies of your project in Lexbox.`}
        </p>
        <p>
          {$t`FieldWorks Lite users will automatically receive changes that were made in FieldWorks Classic. FieldWorks Classic users will see changes that were made in FieldWorks Lite after they do Send/Receive.`}
        </p>
      </div>
    </Popover.Content>
  </Popover.Root>
</p>
{#if syncStatus === SyncStatus.NoAccess}
  <div class="mb-4 border rounded p-4"><NoAccessMessage serverName={server?.displayName} /></div>
{:else if remote.error}
  <p class="mb-4 text-center text-sm text-destructive">{$t`Couldn't get the FieldWorks Classic status from Lexbox.`}</p>
{/if}
{#if hasUnsentChanges}
  <p class="mb-4 text-center text-sm text-warning">{notUploadedMessage}</p>
{/if}

<div class="grid grid-cols-[1fr_auto_1fr] gap-4">
  <div class="border rounded flex flex-col items-center justify-center text-center p-2">
    <FwLiteLogo size={40} class="mb-1" />
    <p><span class="max-xs:hidden">FieldWorks</span> Lite</p>
    <span class="text-sm text-foreground/80">
      <T msg="Last change: #">
        <FormatRelativeDate
          date={lastFwLiteSyncDate}
          showActualDate
          maxUnits={IsMobile.value ? 1 : 2}
          {loading}
          defaultValue={remoteStatus?.status === ProjectSyncStatusEnum.NeverSynced ? $t`Never` : $t`Unknown`}
        />
      </T>
    </span>
  </div>
  <div class="flex flex-col items-center justify-center gap-2">
    {#if syncStatus === SyncStatus.Offline || syncStatus === SyncStatus.NoAccess}
      <Icon icon="i-mdi-cloud-off-outline" class="size-10 m-4" />
    {:else if syncStatus === SyncStatus.NotLoggedIn && server}
      <LoginButton
        text={$t`Log in`}
        status={{ loggedIn: false, server: server }}
        statusChange={(s) => onLoginStatusChange(s)}
      />
    {:else}
      <span class="leading-tight" class:loading-text={loading} class:font-semibold={hgToCrdtCount} class:text-primary={hgToCrdtCount}>
        <Popover.Root>
          <Popover.InfoTrigger>
            {hgToCrdtUnknown ? $t`Unknown` : countToMessage(hgToCrdtCount)}
          </Popover.InfoTrigger>
          <Popover.Content class="max-w-full max-h-[40vh] overflow-y-auto text-sm border-primary space-y-2">
            <span class="text-primary font-semibold text-base">{hgToCrdtUnknown ? $t`Lexbox couldn't count the new FieldWorks Classic commits` : $plural(hgToCrdtCount, {
              one: '# new FieldWorks Classic commit',
              other: '# new FieldWorks Classic commits',
            })}</span>
            <p>
              {$t`The number of FieldWorks Classic commits will not necessarily match the number of changes shown in the sync result message.`}
            </p>
            <Accordion.Root type="single">
              <Accordion.Item class="border-none">
                <Accordion.Trigger class="justify-start gap-2 pt-2 pb-2">
                  {$t`Why is that?`}
                </Accordion.Trigger>
                <Accordion.Content>
                  <div class="flex flex-col gap-2 text-balance">
                    <span>
                      {$t`One FieldWorks Classic commit may consist of changes to multiple entries or fields. On the other hand, a commit may only affect data that is not synced to FieldWorks Lite.`}
                    </span>
                    <span>
                      {$t`Changes can also be the result of fields being added to new versions of FieldWorks Lite.`}
                    </span>
                  </div>
                </Accordion.Content>
              </Accordion.Item>
            </Accordion.Root>
          </Popover.Content>
        </Popover.Root>
      </span>
      <SyncArrow dir="left" class={cn(hgToCrdtCount && 'text-primary')} tailLength={120} size={1.25} />
      <Button
        loading={syncing === 'classic'}
        disabled={(!!syncing && syncing !== 'classic') || !canSync || !remoteStatus}
        onclick={onSyncClick}
        class="my-1"
        icon="i-mdi-sync"
        iconProps={{ class: 'size-5' }}
      >
        {$t`Sync`}
      </Button>
      <SyncArrow dir="right" class={cn(crdtToHgCount && 'text-primary')} tailLength={120} size={1.25} />
      <span class="leading-tight" class:loading-text={loading} class:font-semibold={crdtToHgCount} class:text-primary={crdtToHgCount}>

        <Popover.Root>
          <Popover.InfoTrigger>
            {countToMessage(crdtToHgCount)}
          </Popover.InfoTrigger>
          <Popover.Content class="max-w-full max-h-[40vh] overflow-y-auto text-sm border-primary space-y-2">
            <span class="text-primary font-semibold text-base">{$plural(crdtToHgCount, {
              one: '# new FieldWorks Lite commit',
              other: '# new FieldWorks Lite commits',
            })}</span>
            <p>
              {$t`The number of FieldWorks Lite commits will not necessarily match the number of changes shown in the sync result message.`}
            </p>
            <Accordion.Root type="single">
              <Accordion.Item class="border-none">
                <Accordion.Trigger class="justify-start gap-2 pt-2 pb-2">
                  {$t`Why is that?`}
                </Accordion.Trigger>
                <Accordion.Content>
                  <div class="flex flex-col gap-2 text-balance">
                    <span>
                      {$t`Changing the same field twice, for example, can result in two commits but only one change that needs to be applied to FieldWorks Classic. Commits can also consist of multiple changes.`}
                    </span>
                  </div>
                </Accordion.Content>
              </Accordion.Item>
            </Accordion.Root>
          </Popover.Content>
        </Popover.Root>
      </span>
    {/if}
  </div>
  <div class="border rounded flex flex-col items-center justify-center text-center p-2">
    <Icon src={flexLogo} class="size-10 mb-1" alt={$t`FieldWorks logo`} />
    <p><span class="max-xs:hidden">FieldWorks </span> Classic</p>
    <span class="text-sm text-foreground/80">
      <T msg="Last change: #">
        <FormatRelativeDate
          date={lastFlexSyncDate}
          showActualDate
          maxUnits={IsMobile.value ? 1 : 2}
          {loading}
          defaultValue={remoteStatus?.status === ProjectSyncStatusEnum.NeverSynced ? $t`Never` : $t`Unknown`}
        />
      </T>
    </span>
  </div>
</div>
