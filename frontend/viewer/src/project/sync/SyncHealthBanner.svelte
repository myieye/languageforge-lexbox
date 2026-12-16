<script lang="ts">
  import {t, plural} from 'svelte-i18n-lingui';
  import {Icon} from '$lib/components/ui/icon';
  import {Button} from '$lib/components/ui/button';
  import {formatRelativeDate} from '$lib/components/ui/format';
  import LoginButton from '$lib/auth/LoginButton.svelte';
  import {useProjectContext} from '$project/project-context.svelte';
  import {useProjectStorage} from '$lib/storage';
  import {useSyncHealth, type SyncBannerKind} from './sync-health.svelte';
  import {watch} from 'runed';
  import {cn} from '$lib/utils';

  const SNOOZE_MS = 24 * 60 * 60 * 1000;

  const syncHealth = useSyncHealth();
  const projectContext = useProjectContext();
  const snoozeStorage = useProjectStorage().syncBannerSnooze;
  const snoozedUntil = $derived<Partial<Record<SyncBannerKind, number>>>(parseSnooze(snoozeStorage.current));

  function parseSnooze(value: string) {
    try {
      return value ? JSON.parse(value) as Partial<Record<SyncBannerKind, number>> : {};
    } catch {
      return {};
    }
  }

  const banner = $derived.by(() => {
    const kind = syncHealth.banner;
    if (!kind || snoozeStorage.loading) return undefined;
    if ((snoozedUntil[kind] ?? 0) > Date.now()) return undefined;
    return kind;
  });

  watch(() => banner, kind => {
    if (kind) syncHealth.track(kind, 'shown');
  });

  function snooze(kind: SyncBannerKind) {
    syncHealth.track(kind, 'dismissed');
    void snoozeStorage.set(JSON.stringify({...snoozedUntil, [kind]: Date.now() + SNOOZE_MS}));
  }

  const lastShared = $derived(formatRelativeDate(syncHealth.health?.lastSyncDate, undefined,
    {defaultValue: '', now: new Date(), maxUnits: 1, smallestUnit: 'hours'}));
  const changesOnDevice = $derived($plural(syncHealth.localChanges,
    {one: '# change is only on this device.', other: '# changes are only on this device.'}));
  // The first part is in bold
  const message = $derived.by((): [string, string] => {
    switch (banner) {
      case 'logged-out':
        return [$t`You're logged out, so your changes aren't being shared with your team.`,
          syncHealth.localChanges > 0 ? changesOnDevice : ''];
      case 'unshared':
        return [changesOnDevice, [
          lastShared ? $t`Last shared ${lastShared}.` : '',
          !syncHealth.online ? $t`Connect to the internet to share them.` : '',
        ].filter(Boolean).join(' ')];
      default:
        return ['', $t`This project last synced ${lastShared}. You may be missing your team's changes.`];
    }
  });
</script>

<div role="status">
  {#if syncHealth.syncingAfterLogin}
    <div class="flex items-center gap-2 border-b bg-muted/60 px-4 py-2 text-sm">
      <Icon icon="i-mdi-loading" class="size-5 shrink-0 animate-spin text-muted-foreground" />
      <span>{$t`Syncing...`}</span>
    </div>
  {:else if syncHealth.justSynced}
    <div class="flex items-center gap-2 border-b border-emerald-600/30 bg-emerald-500/10 px-4 py-2 text-sm">
      <Icon icon="i-mdi-check-circle-outline" class="size-5 shrink-0 text-emerald-700 dark:text-emerald-400" />
      <span class="font-medium">{$t`Synced`}</span>
    </div>
  {:else if banner}
    {@const urgent = banner !== 'stale'}
    <div class={cn('flex flex-wrap items-center gap-x-4 gap-y-2 border-b px-4 py-2 text-sm',
      urgent ? 'border-amber-600/30 bg-amber-500/10 dark:border-amber-400/30' : 'bg-muted/60')}>
      <div class="flex min-w-[min(100%,18rem)] flex-1 items-start gap-2.5">
        <Icon
          icon={banner === 'logged-out' ? 'i-mdi-account-alert-outline' : banner === 'unshared' ? 'i-mdi-cloud-upload-outline' : 'i-mdi-cloud-refresh-outline'}
          class={cn('mt-px size-5 shrink-0', urgent ? 'text-amber-700 dark:text-amber-400' : 'text-muted-foreground')} />
        <p class="text-pretty">
          <span class="font-medium">{message[0]}</span>
          {message[1]}
        </p>
      </div>
      <div class="ms-auto flex shrink-0 items-center gap-2">
        <Button variant="ghost" size="sm" onclick={() => snooze(banner)}>{$t`Not now`}</Button>
        {#if banner === 'logged-out' && projectContext.server}
          <LoginButton
            status={{server: projectContext.server, loggedIn: false}}
            text={$t`Log in`}
            variant="default"
            size="sm"
            onLoginClick={leavesPage => {
              syncHealth.track(banner, 'log-in-clicked');
              if (leavesPage) syncHealth.markLoginReturn();
            }}
            statusChange={status => { if (status === 'logged-in') void syncHealth.afterLogin(); }} />
        {:else if banner !== 'logged-out'}
          <Button size="sm" icon="i-mdi-sync" loading={syncHealth.syncing} disabled={!syncHealth.online}
            onclick={() => syncHealth.syncNow()}>
            {$t`Sync now`}
          </Button>
        {/if}
      </div>
    </div>
  {/if}
</div>
