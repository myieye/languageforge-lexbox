<script lang="ts" module>
  export type View = 'add-words' | 'dashboard' | 'browse' | 'reversal' | 'tasks' | 'duplicates' | 'activity' | 'plugins' | 'media-manager';
</script>

<script lang="ts">
  import * as Sidebar from '$lib/components/ui/sidebar';
  import {Icon} from '$lib/components/ui/icon';
  import type {IconClass} from '../lib/icon-class';
  import {useFwLiteConfig} from '../lib/services/service-provider';
  import ProjectDropdown from './ProjectDropdown.svelte';
  import {plural, t} from 'svelte-i18n-lingui';
  import ThemePicker from '$lib/components/ThemePicker.svelte';
  import {onDestroy} from 'svelte';
  import {navigate, useRouter} from 'svelte-routing';
  import type {IProjectModel} from '$lib/dotnet-types';
  import {usePrimaryAction} from './SidebarPrimaryAction.svelte';
  import DevContent, {devModeToggle} from '$lib/layout/DevContent.svelte';
  import TroubleshootDialog from '$lib/troubleshoot/TroubleshootDialog.svelte';
  import FeedbackDialog from '$lib/about/FeedbackDialog.svelte';
  import PrivacyDialog from '$lib/about/PrivacyDialog.svelte';
  import SyncDialog from './SyncDialog.svelte';
  import SyncStatusDot from './sync/SyncStatusDot.svelte';
  import {useFeatures} from '$lib/services/feature-service';
  import {useProjectStats} from '$project/data';
  import {useReversalIndexes} from '$project/reversal/reversal-indexes';
  import {useViewService} from '$lib/views/view-service.svelte';
  import {pt} from '$lib/views/view-text';
  import {formatNumber} from '$lib/components/ui/format';
  import {useProjectEventBus} from '$lib/services/event-bus';
  import {SyncStatus} from '$lib/dotnet-types/generated-types/LexCore/Sync/SyncStatus';
  import LocalizationPicker from '$lib/i18n/LocalizationPicker.svelte';
  import {useProjectContext} from '$project/project-context.svelte';
  import DevToolsDialog from '$lib/layout/DevToolsDialog.svelte';
  import KeyboardShortcutsDialog from '$lib/shortcuts/KeyboardShortcutsDialog.svelte';
  import {usePlatformFeaturesService} from '$lib/services/platform-features-service';
  import Anchor from '$lib/components/ui/anchor/anchor.svelte';
  import {docsUrl} from '$lib/updates/utils';
  import {guidePageFor} from './guide-pages';
  import UpdateDialog from '$lib/updates/UpdateDialog.svelte';
  import WhatsNewDialog from '$lib/whats-new/WhatsNewDialog.svelte';
  import WhatsNewBadge from '$lib/whats-new/WhatsNewBadge.svelte';
  import {whatsNew} from '$lib/whats-new/whats-new.svelte';
  import * as Collapsible from '$lib/components/ui/collapsible';
  import {cn} from '$lib/utils';
  import {PersistedState, resource} from 'runed';
  import {confirmLeave} from '$lib/utils/leave-guard';

  const config = useFwLiteConfig();
  const projectContext = useProjectContext();
  const features = useFeatures();
  const platform = usePlatformFeaturesService();
  const stats = useProjectStats();
  const projectEventBus = useProjectEventBus();
  let syncStatus = $state<SyncStatus>();
  const viewService = useViewService();
  const reversalIndexes = useReversalIndexes();
  let syncCount = $state(0);
  projectEventBus.onSync(e => {
    syncStatus = e.status;
    syncCount++;
    // the first reversal entries can come with any sync
    if (e.status === SyncStatus.Success) void reversalIndexes.refetch();
  });
  // An edit starts a sync, so counting after each sync is usually enough, and the dot doesn't flash on every edit
  const unsent = resource([() => projectContext.syncService, () => syncCount], async ([service], _prev, {signal}) => {
    const count = await service?.countUnsentChanges();
    signal.throwIfAborted();
    return count ?? undefined;
  });
  // On a bad connection that sync can take minutes, and meanwhile the dot shouldn't say that everything was sent
  let recount: ReturnType<typeof setTimeout> | undefined;
  projectEventBus.onEntriesChanged(() => recount ??= setTimeout(() => {
    recount = undefined;
    void unsent.refetch();
  }, 5000));
  onDestroy(() => clearTimeout(recount));
  const unsentCount = $derived(unsent.error ? undefined : unsent.current);
  const syncLabel = $derived.by(() => {
    switch (syncStatus) {
      case SyncStatus.Offline: return $t`Offline`;
      case SyncStatus.NotLoggedIn: return $t`Not logged in`;
      case SyncStatus.NoServer: return projectContext.projectData?.serverId ? $t`No server configured` : $t`Only on this device`;
      case SyncStatus.UnknownError: return $t`Sync failed`;
      case SyncStatus.NoAccess: return $t`No access to this project`;
    }
    if (!syncStatus || unsentCount === undefined) return $t`Sync status unknown`;
    return unsentCount
      ? $plural(unsentCount, {one: "# change on this device hasn't been sent yet.", other: "# changes on this device haven't been sent yet."})
      : $t`Synced`;
  });

  // Only when it stops working: an edit starts a sync, so "Synced" would be said all the time
  const syncAnnouncement = $derived(syncStatus && [SyncStatus.Offline, SyncStatus.NotLoggedIn, SyncStatus.UnknownError].includes(syncStatus)
    ? syncLabel : '');

  // a sync with another device or a folder only tells that entries changed
  projectEventBus.onEntriesChanged(() => void reversalIndexes.refetch());

  async function handleProjectSelect(selectedProject: IProjectModel) {
    if (!await confirmLeave()) return;
    if (selectedProject.fwdata) {
      navigate('/fwdata/' + selectedProject.code);
    } else if (selectedProject.crdt) {
      navigate('/project/' + selectedProject.code);
    }
  }

  let sidebar: Sidebar.Root | undefined = $state();
  const primaryAction = usePrimaryAction();

  const {base, activeRoute} = useRouter();
  async function goto(view: string) {
    if (!await confirmLeave()) return;
    navigate(`${$base.uri}/${view}`, {blurActiveElement: false});
  }

  let troubleshootDialog = $state<TroubleshootDialog>();
  let syncDialog = $state<SyncDialog>();
  let updateDialogOpen = $state(false);
  let whatsNewOpen = $state(false);
  let helpTrigger = $state<HTMLElement | null>(null);
  let feedbackOpen = $state(false);
  let shortcutsOpen = $state(false);
  let privacyOpen = $state(false);

  const views = $derived<View[]>([
    ...(features.write ? ['add-words'] as const : []),
    'dashboard',
    'browse',
    ...(viewService.ready && reversalIndexes.current.length ? ['reversal'] as const : []),
    ...(!projectContext.featuresLoaded || features.write ? ['tasks'] as const : []),
    ...(features.mergeEntries ? ['duplicates'] as const : []),
    ...(features.history ? ['activity'] as const : []),
    ...(features.plugins ? ['plugins'] as const : []),
    ...(projectContext.mediaFilesService ? ['media-manager'] as const : []),
  ]);

  const helpOpen = new PersistedState('fw-lite-sidebar-help-open', false);
  let helpGroup = $state<HTMLElement | null>(null);
  /** It is at the bottom: on a phone, what it opens would be below the screen */
  function showHelp(open: boolean) {
    if (open) helpGroup?.scrollIntoView({block: 'nearest', behavior: 'smooth'});
  }
</script>

{#snippet ViewButton(view: View, icon: IconClass, label: string, stat?: string)}
  <Sidebar.MenuItem>
    <Sidebar.MenuButton onclick={() => {void goto(view); sidebar?.closeOverlay()}} isActive={$activeRoute?.uri.endsWith(view)}
      aria-current={$activeRoute?.uri.endsWith(view) ? 'page' : undefined}>
      <Icon {icon} />
      <span>{label}</span>
      {#if stat}
        <span class="text-right grow">{stat}</span>
      {/if}
    </Sidebar.MenuButton>
  </Sidebar.MenuItem>
{/snippet}
<Sidebar.Root variant="inset" bind:this={sidebar}>
  <Sidebar.Header class="relative">
    <div class="flex flex-col gap-2">
      <div class="flex flex-row items-center gap-1">
        <ProjectDropdown
          onSelect={handleProjectSelect}
        />
        <ThemePicker variant="ghost" />
      </div>
      <div class="mx-auto">
        {@render primaryAction.snippet?.(sidebar?.isOpen())}
      </div>
    </div>
  </Sidebar.Header>
  <Sidebar.Content>
    <Sidebar.Group>
      <Sidebar.GroupLabel>{$t`Dictionary`}</Sidebar.GroupLabel>
      <Sidebar.GroupContent>
        <Sidebar.Menu>
          {#if views.includes('add-words')}
            {@render ViewButton('add-words', 'i-mdi-microphone-plus', $t`Add words`)}
          {/if}
          {@render ViewButton('dashboard', 'i-mdi-view-dashboard', $t`Dashboard`)}
          {@render ViewButton('browse', 'i-mdi-book-alphabet', $t`Browse`, formatNumber(stats.current?.totalEntryCount))}
          {#if views.includes('reversal')}
            {@render ViewButton('reversal', 'i-mdi-book-arrow-left-outline', pt($t`Reversal index`, $t`Meaning index`, viewService.currentView))}
          {/if}
          {#if views.includes('tasks')}
            {@render ViewButton('tasks', 'i-mdi-checkbox-marked', $t`Tasks`)}
          {/if}
          {#if views.includes('duplicates')}
            {@render ViewButton('duplicates', 'i-mdi-call-merge', $t`Possible duplicates`)}
          {/if}

          {#if views.includes('activity')}
            {@render ViewButton('activity', 'i-mdi-chart-line', $t`Activity`)}
          {/if}
          {#if views.includes('plugins')}
            {@render ViewButton('plugins', 'i-mdi-puzzle', $t`Plugins`)}
          {/if}
          {#if views.includes('media-manager')}
            {@render ViewButton('media-manager', 'i-mdi-image', $t`Media manager`)}
          {/if}
        </Sidebar.Menu>
      </Sidebar.GroupContent>
    </Sidebar.Group>
    <div class="grow"></div>
    <DevContent>
      <Sidebar.Group>
        <Sidebar.GroupContent>
          <Sidebar.Menu>
            <Sidebar.MenuItem>
              <DevToolsDialog>
                {#snippet trigger({ props })}
                  <Sidebar.MenuButton {...props}>
                    <Icon icon="i-mdi-code-tags" />
                    Dev Tools
                  </Sidebar.MenuButton>
                {/snippet}
              </DevToolsDialog>
            </Sidebar.MenuItem>
          </Sidebar.Menu>
        </Sidebar.GroupContent>
      </Sidebar.Group>
      <div class="grow"></div>
    </DevContent>
      <Sidebar.Group>
        <Sidebar.GroupContent>
          <Sidebar.Menu>
              {#if features.sync}
                <Sidebar.MenuItem>
                  <Sidebar.MenuButton onclick={() => syncDialog?.open()} class="justify-between" tooltipContent={syncLabel}>
                    <div class="flex items-center gap-2">
                      <Icon icon="i-mdi-sync"/>
                      <span>{$t`Sync changes`}</span>
                    </div>
                    <SyncStatusDot {syncStatus} unsent={unsentCount} label={syncLabel} />
                  </Sidebar.MenuButton>
                </Sidebar.MenuItem>
              {/if}
            <DevContent>
              <Sidebar.MenuItem>
                <Sidebar.MenuButton>
                  <Icon icon="i-mdi-account" />
                  <span>{$t`Account`}</span>
                </Sidebar.MenuButton>
              </Sidebar.MenuItem>
              <Sidebar.MenuItem>
                <Sidebar.MenuButton>
                  <Icon icon="i-mdi-cog" />
                  <span>{$t`Settings`}</span>
                </Sidebar.MenuButton>
              </Sidebar.MenuItem>
            </DevContent>
          </Sidebar.Menu>
        </Sidebar.GroupContent>
      </Sidebar.Group>

    <Sidebar.Group class="paratext:hidden">
      <Sidebar.Menu>
        <Sidebar.MenuItem>
          <Sidebar.MenuButton onclick={async () => { if (await confirmLeave()) navigate('/'); }}>
            <Icon icon="i-mdi-close" />
            <span>{$t`Close dictionary`}</span>
          </Sidebar.MenuButton>
        </Sidebar.MenuItem>
      </Sidebar.Menu>
    </Sidebar.Group>

    {#if whatsNew.announce}
      <Sidebar.Group>
        <Sidebar.Menu>
          <Sidebar.MenuItem>
            <Sidebar.MenuButton onclick={() => whatsNewOpen = true}>
              <Icon icon="i-mdi-gift-outline" />
              <span class="flex grow items-center gap-2">{$t`What's new`} <WhatsNewBadge /></span>
            </Sidebar.MenuButton>
          </Sidebar.MenuItem>
        </Sidebar.Menu>
      </Sidebar.Group>
    {/if}

    <Collapsible.Root bind:ref={helpGroup} bind:open={helpOpen.current} onOpenChangeComplete={showHelp} class="group/help">
      <Sidebar.Group>
        <Sidebar.GroupLabel>
          {#snippet child({props})}
            <Collapsible.Trigger {...props} bind:ref={helpTrigger} class={cn(props.class as string, 'w-full cursor-pointer hover:bg-sidebar-accent hover:text-sidebar-accent-foreground')}>
              <span>{$t`Help & more`}</span>
              <Icon icon="i-mdi-chevron-down" class="ml-auto transition-transform group-data-[state=open]/help:rotate-180" />
            </Collapsible.Trigger>
          {/snippet}
        </Sidebar.GroupLabel>
        <Collapsible.Content class="overflow-hidden">
          <Sidebar.GroupContent>
            <Sidebar.Menu>
              <Sidebar.MenuItem>
                <Sidebar.MenuButton>
                  {#snippet child({props})}
                    <Anchor {...props} href={docsUrl(guidePageFor($activeRoute?.uri))} target="_blank" rel="noopener noreferrer">
                      <Icon icon="i-mdi-book-open-page-variant" />
                      <span class="grow">{$t`User guide`}</span>
                      <Icon icon="i-mdi-open-in-new" />
                    </Anchor>
                  {/snippet}
                </Sidebar.MenuButton>
              </Sidebar.MenuItem>
              {#if !whatsNew.announce && !projectContext.inParatext}
                <Sidebar.MenuItem>
                  <Sidebar.MenuButton onclick={() => whatsNewOpen = true}>
                    <Icon icon="i-mdi-gift-outline" />
                    <span>{$t`What's new`}</span>
                  </Sidebar.MenuButton>
                </Sidebar.MenuItem>
              {/if}
              <Sidebar.MenuItem>
                <Sidebar.MenuButton onclick={() => updateDialogOpen = true}>
                  <Icon icon="i-mdi-update" />
                  {$t`Updates`}
                </Sidebar.MenuButton>
              </Sidebar.MenuItem>
              <Sidebar.MenuItem>
                <Sidebar.MenuButton onclick={() => feedbackOpen = true}>
                  <Icon icon="i-mdi-message" />
                  <span>{$t`Feedback & support`}</span>
                </Sidebar.MenuButton>
              </Sidebar.MenuItem>
              <Sidebar.MenuItem>
                <Sidebar.MenuButton onclick={() => privacyOpen = true}>
                  <Icon icon="i-mdi-shield-account-outline" />
                  <span>{$t`Privacy`}</span>
                </Sidebar.MenuButton>
              </Sidebar.MenuItem>
              {#if platform.features.hasHardwareKeyboard}
                <Sidebar.MenuItem>
                  <Sidebar.MenuButton onclick={() => shortcutsOpen = true}>
                    <Icon icon="i-mdi-keyboard-outline" />
                    <span>{$t`Keyboard shortcuts`}</span>
                  </Sidebar.MenuButton>
                </Sidebar.MenuItem>
              {/if}
              <Sidebar.MenuItem>
                <Sidebar.MenuButton onclick={() => troubleshootDialog?.open(projectContext.projectCode)}>
                  <Icon icon="i-mdi-help-circle" />
                  <span>{$t`Troubleshoot`}</span>
                </Sidebar.MenuButton>
              </Sidebar.MenuItem>
              <Sidebar.MenuItem>
                <LocalizationPicker inSidebar />
              </Sidebar.MenuItem>
            </Sidebar.Menu>
          </Sidebar.GroupContent>
        </Collapsible.Content>
      </Sidebar.Group>
    </Collapsible.Root>
  </Sidebar.Content>
  <Sidebar.Footer>
      <div class="text-xs text-muted-foreground py-2 m-auto">
        <div data-testid="app-version">FieldWorks Lite {config.appVersion}</div>
        <div data-testid="made-with" {@attach devModeToggle}>{$t`Made with ❤️ from 🇦🇹 🇹🇭 🇺🇸`}</div>
      </div>
  </Sidebar.Footer>
  <Sidebar.Rail></Sidebar.Rail>
</Sidebar.Root>

<p class="sr-only" role="status">{syncAnnouncement}</p>
<!--
Keep dialogs out of the sidebar so they aren't destroyed
e.g. when transitioning to mobile
-->
<WhatsNewDialog
  bind:open={whatsNewOpen}
  {views}
  showView={(view) => navigate(`${$base.uri}/${view}`)}
  closeAlso={() => sidebar?.closeOverlay()}
  returnFocusTo={helpTrigger}
/>
<KeyboardShortcutsDialog bind:open={shortcutsOpen}/>
<UpdateDialog bind:open={updateDialogOpen}/>
<TroubleshootDialog bind:this={troubleshootDialog}/>
{#if features.sync}
  <SyncDialog bind:this={syncDialog} {syncStatus} />
{/if}
<FeedbackDialog bind:open={feedbackOpen} />
<PrivacyDialog bind:open={privacyOpen} />
