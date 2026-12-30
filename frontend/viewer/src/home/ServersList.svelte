<script lang="ts">
  import type {IProjectModel, IServerProjects, IServerStatus} from '$lib/dotnet-types';
  import {useAuthService, useProjectsService} from '$lib/services/service-provider';
  import {Loader} from './loader.svelte';
  import RetryMessage from './RetryMessage.svelte';
  import HomeRowPlaceholders from './HomeRowPlaceholders.svelte';
  import HomeSectionHeading from './HomeSectionHeading.svelte';
  import {projectDownloads} from '$lib/open-project/project-downloads.svelte';
  import {watch} from 'runed';
  import Server from './Server.svelte';

  interface Props {
    localProjects: IProjectModel[];
    refreshProjects: () => Promise<void>;
  }

  const {localProjects, refreshProjects}: Props = $props();

  const projectsService = useProjectsService();
  const authService = useAuthService();

  const servers = new Loader(() => authService.servers());
  // one request per server, so a server that doesn't answer holds up nobody else
  let projects = $state.raw<Record<string, Loader<IServerProjects | undefined, [force?: boolean]>>>({});

  // another account starts over: its projects aren't those of the one before
  function key({server, loggedInAs}: IServerStatus) {
    return `${server.id} ${loggedInAs ?? ''}`;
  }

  function createProjectsLoader(serverId: string) {
    return new Loader(async (force: boolean = false) => {
      const result = await projectsService.serverProjects(serverId, force);
      // an empty list can also mean that the login has expired
      if (!result?.unreachable && !result?.projects.length) await refreshLogins();
      return result;
    });
  }

  /** Also starts loading the projects of accounts that weren't there before */
  async function refreshLogins() {
    await servers.load();
    const known = projects;
    const statuses = servers.value ?? [];
    projects = Object.fromEntries(statuses.map(status => [key(status), known[key(status)] ?? createProjectsLoader(status.server.id)]));
    for (const status of statuses) {
      if (status.loggedIn && !known[key(status)]) void projects[key(status)].load();
    }
  }

  async function refreshServers() {
    const known = projects;
    await refreshLogins();
    const loggedIn = (servers.value ?? []).filter(status => status.loggedIn);
    await Promise.all(loggedIn.filter(status => known[key(status)]).map(status => projects[key(status)].load()));
  }
  void refreshServers();

  async function refreshAll() {
    await refreshProjects();
    await refreshServers();
  }

  function retryUnreachable() {
    for (const loader of Object.values(projects)) {
      if (loader.value?.unreachable || loader.failed) void loader.load();
    }
  }

  watch(() => projectDownloads.homeVersion, () => void refreshAll(), {lazy: true});
</script>

<svelte:window ononline={retryUnreachable}/>

{#each servers.value ?? [] as status (status.server.id)}
  {#if projects[key(status)]}
    <Server {status} projects={projects[key(status)]} {localProjects} {refreshProjects} {refreshAll}/>
  {/if}
{:else}
  {#if servers.loading || servers.failed}
    <section>
      <HomeSectionHeading title={undefined}/>
      <div role="status">
        {#if servers.slow || servers.failed}
          <RetryMessage slow={servers.slow} loading={servers.loading} serverName="Lexbox" hasLocalProjects={localProjects.some(p => p.crdt)} retry={() => void refreshServers()}/>
        {/if}
      </div>
      {#if !servers.slow && !servers.failed}
        <HomeRowPlaceholders/>
      {/if}
    </section>
  {/if}
{/each}
