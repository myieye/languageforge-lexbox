<script lang="ts">
  import {DownloadProjectByCodeResult} from '$lib/dotnet-types/generated-types/FwLiteShared/Projects/DownloadProjectByCodeResult';
  import type {IProjectModel, IServerProjects, IServerStatus} from '$lib/dotnet-types';
  import LoginButton from '$lib/auth/LoginButton.svelte';
  import {useProjectsService} from '$lib/services/service-provider';
  import {t} from 'svelte-i18n-lingui';
  import {Button} from '$lib/components/ui/button';
  import {Icon} from '$lib/components/ui/icon';
  import {AppNotification} from '$lib/notifications/notifications';
  import GetProjectByCodeDialog from '$lib/admin-dialogs/GetProjectByCodeDialog.svelte';
  import type {UserProjectRole} from '$lib/dotnet-types/generated-types/LcmCrdt/UserProjectRole';
  import HomeMessage from './HomeMessage.svelte';
  import HomeRow from './HomeRow.svelte';
  import HomeRowPlaceholders from './HomeRowPlaceholders.svelte';
  import HomeSectionHeading from './HomeSectionHeading.svelte';
  import RetryMessage from './RetryMessage.svelte';
  import type {Loader} from './loader.svelte';
  import {navigate} from 'svelte-routing';
  import {tick} from 'svelte';
  import {SvelteSet} from 'svelte/reactivity';
  import {online} from 'svelte/reactivity/window';

  const projectsService = useProjectsService();

  interface Props {
    status: IServerStatus;
    projects: Loader<IServerProjects | undefined, [force?: boolean]>;
    localProjects: IProjectModel[];
    /** Rereads the projects on this device */
    refreshProjects: () => Promise<void>;
    refreshAll: () => Promise<void>;
  }

  const {status, projects, localProjects, refreshProjects, refreshAll}: Props = $props();

  const server = $derived(status.server);
  const canDownloadByCode = $derived(projects.value?.canDownloadByCode);
  const serverProjects = $derived(projects.value?.projects.filter(p => p.crdt) ?? []);
  const undownloadedProjects = $derived(serverProjects.filter(project => !matchesProject(localProjects, project)?.crdt));
  const placeholders = $derived(status.loggedIn && !projects.value && !projects.failed && !projects.slow);
  const unreachable = $derived(status.loggedIn && !!(projects.value?.unreachable || projects.failed || (projects.slow && !projects.value)));

  const downloading = new SvelteSet<string>();

  async function downloadCrdtProject(project: IProjectModel, row: HTMLElement) {
    downloading.add(project.code);
    try {
      const downloadPromise = projectsService.downloadProject(project);
      AppNotification.promise(downloadPromise, {
        loading: $t`Downloading ${project.name}...`,
        success: () => $t`Downloaded ${project.name}`,
        error: () => $t`Failed to download ${project.name}`,
        timeout: 'short',
        action: {
          label: $t`Open`,
          onClick: () => {
            navigate('/project/' + project.code);
          },
        }
      });
      await downloadPromise;
      const hadFocus = row === document.activeElement;
      await refreshProjects();
      await tick();
      // the row is now further up, among the projects on this device
      if (hadFocus) document.querySelector<HTMLElement>(`a[href="/project/${project.code}"]`)?.focus({preventScroll: true});
    } finally {
      downloading.delete(project.code);
    }
  }

  async function downloadCrdtProjectByCode(projectCode: string, userRole: UserProjectRole): Promise<string | undefined> {
    const downloadResult = await projectsService.downloadProjectByCode(projectCode, server, userRole);
    switch(downloadResult)
    {
      case DownloadProjectByCodeResult.Success:
        // the download worked, so a failed refresh mustn't show as a download error in the dialog
        void refreshAll();
        return;
      case DownloadProjectByCodeResult.Forbidden:
        return $t`You don't have permission to download project ${projectCode} from ${server.displayName}`;
      case DownloadProjectByCodeResult.NotCrdtProject:
        return $t`Project ${projectCode} on ${server.displayName} is not yet set up for FieldWorks Lite`;
      case DownloadProjectByCodeResult.ProjectNotFound:
        return $t`Project ${projectCode} not found on ${server.displayName}`;
      case DownloadProjectByCodeResult.ProjectAlreadyDownloaded:
        return $t`You have already downloaded the ${projectCode} project`;
    }
  }

  function validateCodeForDownload(projectCode: string): string | undefined {
    if (localProjects.some(p => p.code === projectCode && p.server?.id === server.id)) {
      return $t`You have already downloaded the ${projectCode} project`;
    }
  }

  function matchesProject(projects: IProjectModel[], project: IProjectModel): IProjectModel | undefined {
    if (project.id) {
      return projects.find(p => p.id == project.id && p.server?.id == project.server?.id);
    }
    return undefined;
  }

  let getProjectByCodeDialog: GetProjectByCodeDialog|undefined;
  function getProjectByCode() {
    getProjectByCodeDialog?.openDialog();
  }
</script>

{#snippet whereAreMyProjects(label: string)}
  <Button variant="link" target="_blank" href="{server.authority}/wheresMyProject">
    {label}
    <Icon icon="i-mdi-open-in-new" class="size-4"/>
  </Button>
{/snippet}

<GetProjectByCodeDialog
  bind:this={getProjectByCodeDialog}
  onDownloadProject={downloadCrdtProjectByCode}
  validateCode={validateCodeForDownload}
  />
<section id={server.id}>
  <HomeSectionHeading title={$t`${server.displayName} Server`}>
    {#if status.loggedIn}
      <Button icon="i-mdi-refresh"
              title={$t`Refresh Projects`}
              loading={projects.loading}
              variant="ghost"
              size="icon"
              onclick={() => void projects.load(true)}/>
      <LoginButton {status} statusChange={() => refreshAll()}/>
    {/if}
  </HomeSectionHeading>

  <div role="status">
    {#if placeholders}
      <span class="sr-only">{$t`Loading projects from ${server.displayName}...`}</span>
    {:else if unreachable}
      <RetryMessage serverName={server.displayName}
                    slow={projects.slow}
                    loading={projects.loading}
                    hasLocalProjects={localProjects.some(p => p.crdt)}
                    retry={() => void projects.load(true)}/>
    {/if}
  </div>

  {#if !status.loggedIn}
    <HomeMessage message={online.current === false
      ? $t`You appear to be offline. Connect to the internet to log in.`
      : $t`Log in to download your projects from ${server.displayName}.`}>
      <LoginButton {status} statusChange={() => refreshAll()}/>
    </HomeMessage>
  {:else if placeholders}
    <HomeRowPlaceholders/>
  {:else}
    {#each undownloadedProjects as project (project.id)}
      <HomeRow icon="i-mdi-cloud"
               title={project.name}
               code={project.code}
               busy={downloading.has(project.code) ? $t`Downloading...` : undefined}
               onclick={e => void downloadCrdtProject(project, e.currentTarget)}>
        {#snippet action()}
          <span class="flex shrink-0 items-center gap-2 text-sm font-medium">
            {$t`Download`}<Icon icon="i-mdi-book-arrow-down-outline"/>
          </span>
        {/snippet}
      </HomeRow>
    {:else}
      {#if !unreachable}
        <HomeMessage message={serverProjects.length
          ? $t`All your projects from ${server.displayName} are on this device.`
          : $t`Your account on ${server.displayName} has no projects for FieldWorks Lite yet.`}>
          {@render whereAreMyProjects(serverProjects.length ? $t`I don't see my project` : $t`Where are my projects?`)}
        </HomeMessage>
      {/if}
    {/each}
    {#if canDownloadByCode}
      <HomeRow icon="i-mdi-download" title={$t`Download unlisted project`} onclick={getProjectByCode}/>
    {/if}
    {#if undownloadedProjects.length}
      <div class="text-center">{@render whereAreMyProjects($t`I don't see my project`)}</div>
    {/if}
  {/if}
</section>
