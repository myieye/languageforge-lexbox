<script lang="ts">
  // Throwaway: design B of the home screen, one list for everything. Run localStorage.setItem('home-design', 'b') in the console and reload
  import type {IProjectModel, IServerProjects, IServerStatus} from '$lib/dotnet-types';
  import {useAuthService, useProjectsService} from '$lib/services/service-provider';
  import LoginButton from '$lib/auth/LoginButton.svelte';
  import {Button} from '$lib/components/ui/button';
  import {Icon} from '$lib/components/ui/icon';
  import Loading from '$lib/components/Loading.svelte';
  import FwLiteLogo from '$lib/components/FwLiteLogo.svelte';
  import {SvelteSet} from 'svelte/reactivity';
  import HomeRow from './HomeRow.svelte';
  import HomeRowPlaceholders from './HomeRowPlaceholders.svelte';

  const projectsService = useProjectsService();
  const authService = useAuthService();
  let local = $state<IProjectModel[]>();
  let servers = $state<IServerStatus[]>([]);
  let remote = $state<Record<string, IServerProjects | undefined>>({});
  const downloading = new SvelteSet<string>();

  async function load() {
    local = await projectsService.localProjects();
    servers = await authService.servers();
    await Promise.all(servers.map(async ({server}) => remote[server.id] = await projectsService.serverProjects(server.id, false)));
  }
  void load();

  const all = $derived([
    ...(local ?? []).map(project => ({project, here: true})),
    ...Object.values(remote).flatMap(r => r?.projects ?? [])
      .filter(p => p.crdt && !local?.some(l => l.id === p.id)).map(project => ({project, here: false})),
  ].sort((a, b) => a.project.name.localeCompare(b.project.name)));

  async function download(project: IProjectModel) {
    downloading.add(project.code);
    try {
      await projectsService.downloadProject(project);
      local = await projectsService.localProjects();
    } finally {
      downloading.delete(project.code);
    }
  }
</script>

{#each servers as status (status.server.id)}
  {@const answer = remote[status.server.id]}
  <div class="mb-2 flex min-h-10 items-center gap-2 px-2 text-sm" role="status">
    <span class="grow">
      {status.server.displayName}:
      {#if !status.loggedIn}not logged in
      {:else if !answer}checking for projects...
      {:else if answer.unreachable}can't be reached
      {:else}{answer.projects.length} projects{/if}
    </span>
    {#if status.loggedIn && !answer}<Loading/>{/if}
    {#if answer?.unreachable}<Button variant="secondary" size="sm" onclick={() => void load()}>Try again</Button>{/if}
    <LoginButton {status} statusChange={() => void load()}/>
  </div>
{/each}
{#if !local}<HomeRowPlaceholders/>{/if}
{#each all as {project, here} (project.code)}
  <HomeRow title={project.name} code={project.code}
           subtitle={here ? 'On this device' : 'Not on this device'}
           href={here ? `/project/${project.code}` : undefined}
           busy={downloading.has(project.code) ? 'Downloading...' : undefined}
           onclick={() => void download(project)}>
    {#snippet icon()}{#if here}<FwLiteLogo/>{:else}<Icon icon="i-mdi-cloud"/>{/if}{/snippet}
    {#snippet action()}<Icon icon={here ? 'i-mdi-chevron-right' : 'i-mdi-book-arrow-down-outline'}/>{/snippet}
  </HomeRow>
{/each}
