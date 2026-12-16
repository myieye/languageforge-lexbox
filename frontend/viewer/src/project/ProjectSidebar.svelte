<script lang="ts" module>
  export type View = 'dashboard' | 'browse' | 'tasks' | 'activity' | 'plugins' | 'media-manager';
</script>

<script lang="ts">
  import * as Sidebar from '$lib/components/ui/sidebar';
  import {Icon} from '$lib/components/ui/icon';
  import type {IconClass} from '../lib/icon-class';
  import {useFwLiteConfig} from '../lib/services/service-provider';
  import ProjectDropdown from './ProjectDropdown.svelte';
  import {t, plural} from 'svelte-i18n-lingui';
  import ThemePicker from '$lib/components/ThemePicker.svelte';
  import {navigate, useRouter} from 'svelte-routing';
  import type {IProjectModel} from '$lib/dotnet-types';
  import {usePrimaryAction} from './SidebarPrimaryAction.svelte';
  import DevContent, {devModeToggle} from '$lib/layout/DevContent.svelte';
  import TroubleshootDialog from '$lib/troubleshoot/TroubleshootDialog.svelte';
  import FeedbackDialog from '$lib/about/FeedbackDialog.svelte';
  import PrivacyDialog from '$lib/about/PrivacyDialog.svelte';
  import SyncDialog from './SyncDialog.svelte';
  import {useFeatures} from '$lib/services/feature-service';
  import {useProjectStats} from '$project/data';
  import {formatNumber} from '$lib/components/ui/format';
  import {useSyncHealth} from '$project/sync/sync-health.svelte';
  import LocalizationPicker from '$lib/i18n/LocalizationPicker.svelte';
  import {useProjectContext} from '$project/project-context.svelte';
  import DevToolsDialog from '$lib/layout/DevToolsDialog.svelte';
  import UpdateDialog from '$lib/updates/UpdateDialog.svelte';
  import * as Collapsible from '$lib/components/ui/collapsible';
  import {cn} from '$lib/utils';
  import {PersistedState} from 'runed';
  import {confirmLeave} from '$lib/utils/leave-guard';

  const config = useFwLiteConfig();
  const projectContext = useProjectContext();
  const features = useFeatures();
  const stats = useProjectStats();
  const syncHealth = useSyncHealth();

  // Local-only projects get no indicator
  const syncState = $derived.by((): {tone: 'synced' | 'waiting' | 'offline' | 'error', text: string, count?: number} | undefined => {
    if (!syncHealth.connected) return undefined;
    const count = syncHealth.localChanges || undefined;
    const waiting = count ? $plural(count, {one: '# change waiting to sync', other: '# changes waiting to sync'}) : undefined;
    if (syncHealth.loggedOut) return {tone: 'waiting', count, text: waiting ? $t`Logged out, ${waiting}` : $t`Logged out`};
    if (waiting) return {tone: 'waiting', count, text: syncHealth.offline ? $t`Offline, ${waiting}` : waiting};
    if (syncHealth.failed) return {tone: 'error', text: $t`Sync failed`};
    if (syncHealth.offline) return {tone: 'offline', text: $t`Offline`};
    if (syncHealth.banner === 'stale') return {tone: 'waiting', text: $t`Not synced recently`};
    return {tone: 'synced', text: $t`Synced`};
  });
  const syncLabel = $derived(syncState ? `${$t`Sync Changes`}: ${syncState.text}` : undefined);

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
    navigate(`${$base.uri}/${view}`);
  }

  let troubleshootDialog = $state<TroubleshootDialog>();
  let syncDialog = $state<SyncDialog>();
  let updateDialogOpen = $state(false);
  let feedbackOpen = $state(false);
  let privacyOpen = $state(false);

  const helpOpen = new PersistedState('fw-lite-sidebar-help-open', false);
</script>

{#snippet ViewButton(view: View, icon: IconClass, label: string, stat?: string)}
  <Sidebar.MenuItem>
    <Sidebar.MenuButton onclick={() => {void goto(view); sidebar?.closeOverlay()}} isActive={$activeRoute?.uri.endsWith(view)}>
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
          {@render ViewButton('dashboard', 'i-mdi-view-dashboard', $t`Dashboard`)}
          {@render ViewButton('browse', 'i-mdi-book-alphabet', $t`Browse`, formatNumber(stats.current?.totalEntryCount))}
          {#if !projectContext.featuresLoaded || features.write}
            {@render ViewButton('tasks', 'i-mdi-checkbox-marked', $t`Tasks`)}
          {/if}

          {#if features.history}
            {@render ViewButton('activity', 'i-mdi-chart-line', $t`Activity`)}
          {/if}
          {#if features.plugins}
            {@render ViewButton('plugins', 'i-mdi-puzzle', $t`Plugins`)}
          {/if}
          {#if projectContext.mediaFilesService}
            {@render ViewButton('media-manager', 'i-mdi-image', $t`Media Manager`)}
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
                  <Sidebar.MenuButton onclick={() => syncDialog?.open()} class="justify-between" aria-label={syncLabel}>
                    {#snippet tooltipContent()}
                      <span>{syncState?.text ?? $t`Sync Changes`}</span>
                    {/snippet}
                    <div class="flex items-center gap-2">
                      <Icon icon="i-mdi-sync"/>
                      <span>{$t`Sync Changes`}</span>
                    </div>
                    {#if syncState}
                      {#if syncState.count}
                        <span class="min-w-5 rounded-full bg-amber-500 px-1.5 text-center text-xs font-semibold leading-5 text-amber-950 tabular-nums">
                          {formatNumber(syncState.count)}
                        </span>
                      {:else}
                        <div class={cn('size-2 rounded-full', {
                          'bg-green-500': syncState.tone === 'synced',
                          'bg-amber-500': syncState.tone === 'waiting',
                          'bg-muted-foreground/50': syncState.tone === 'offline',
                          'bg-red-500': syncState.tone === 'error',
                        })}></div>
                      {/if}
                    {/if}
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
            <span>{$t`Close Dictionary`}</span>
          </Sidebar.MenuButton>
        </Sidebar.MenuItem>
      </Sidebar.Menu>
    </Sidebar.Group>

    <Collapsible.Root bind:open={helpOpen.current} class="group/help">
      <Sidebar.Group>
        <Sidebar.GroupLabel>
          {#snippet child({props})}
            <Collapsible.Trigger {...props} class={cn(props.class as string, 'w-full cursor-pointer hover:bg-sidebar-accent hover:text-sidebar-accent-foreground')}>
              <span>{$t`Help & More`}</span>
              <Icon icon="i-mdi-chevron-down" class="ml-auto transition-transform group-data-[state=open]/help:rotate-180" />
            </Collapsible.Trigger>
          {/snippet}
        </Sidebar.GroupLabel>
        <Collapsible.Content class="overflow-hidden">
          <Sidebar.GroupContent>
            <Sidebar.Menu>
              <Sidebar.MenuItem>
                <Sidebar.MenuButton onclick={() => updateDialogOpen = true}>
                  <Icon icon="i-mdi-update" />
                  {$t`Updates`}
                </Sidebar.MenuButton>
              </Sidebar.MenuItem>
              <Sidebar.MenuItem>
                <Sidebar.MenuButton onclick={() => feedbackOpen = true}>
                  <Icon icon="i-mdi-message" />
                  <span>{$t`Feedback & Support`}</span>
                </Sidebar.MenuButton>
              </Sidebar.MenuItem>
              <Sidebar.MenuItem>
                <Sidebar.MenuButton onclick={() => privacyOpen = true}>
                  <Icon icon="i-mdi-shield-account-outline" />
                  <span>{$t`Privacy`}</span>
                </Sidebar.MenuButton>
              </Sidebar.MenuItem>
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

<!--
Keep dialogs out of the sidebar so they aren't destroyed
e.g. when transitioning to mobile
-->
<UpdateDialog bind:open={updateDialogOpen}/>
<TroubleshootDialog bind:this={troubleshootDialog}/>
{#if features.sync}
  <SyncDialog bind:this={syncDialog} syncStatus={syncHealth.lastStatus} />
{/if}
<FeedbackDialog bind:open={feedbackOpen} />
<PrivacyDialog bind:open={privacyOpen} />
