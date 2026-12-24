<script lang="ts">
  import type {IProjectModel, IServerProjects, IServerStatus} from '$lib/dotnet-types';
  import {useAuthService, useProjectsService} from '$lib/services/service-provider';
  import {Loader} from './loader.svelte';
  import RetryMessage from './RetryMessage.svelte';
  import HomeRowPlaceholders from './HomeRowPlaceholders.svelte';
  import HomeSectionHeading from './HomeSectionHeading.svelte';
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

  async function refreshLogins() {
    await servers.load();
    const statuses = servers.value ?? [];
    projects = Object.fromEntries(statuses.map(status => [key(status), projects[key(status)] ?? createProjectsLoader(status.server.id)]));
  }

  async function refreshServers() {
    await refreshLogins();
    const loggedIn = (servers.value ?? []).filter(status => status.loggedIn);
    await Promise.all(loggedIn.map(status => projects[key(status)].load()));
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
