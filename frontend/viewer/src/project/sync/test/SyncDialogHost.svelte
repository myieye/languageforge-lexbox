<script lang="ts">
  import {Router} from 'svelte-routing';
  import type {IMiniLcmJsInvokable} from '$lib/dotnet-types';
  import type {ISyncServiceJsInvokable} from '$lib/dotnet-types/generated-types/FwLiteShared/Services/ISyncServiceJsInvokable';
  import type {IProjectData} from '$lib/dotnet-types/generated-types/LcmCrdt/IProjectData';
  import {initProjectContext} from '$project/project-context.svelte';
  import SyncDialog from '../../SyncDialog.svelte';
  import type {SyncStatus} from '$lib/dotnet-types/generated-types/LexCore/Sync/SyncStatus';
  import {useProjectEventBus} from '$lib/services/event-bus';
  import {untrack} from 'svelte';

  const {syncService, supportedFeatures, syncStatus, projectData, inParatext = false}: {
    syncService: ISyncServiceJsInvokable,
    supportedFeatures: IMiniLcmJsInvokable['supportedFeatures'],
    syncStatus?: SyncStatus,
    /** Without a serverId the project isn't on Lexbox. */
    projectData?: IProjectData,
    inParatext?: boolean,
  } = $props();

  const projectContext = initProjectContext({
    api: {supportedFeatures: untrack(() => supportedFeatures)} as unknown as IMiniLcmJsInvokable,
    projectName: 'test-project',
    projectCode: 'test-project',
    server: untrack(() => projectData && !projectData.serverId) ? undefined : {id: 'test-server', displayName: 'Lexbox', authority: 'https://test-server.com'},
    projectData: untrack(() => projectData),
    syncService: untrack(() => syncService),
  });
  projectContext.inParatext = untrack(() => inParatext);
  const projectEventBus = useProjectEventBus();
  export function notifySync(status: SyncStatus) {
    projectEventBus.notifySync(status);
  }
  let dialog = $state<SyncDialog>();
  export function open() {
    dialog?.open();
  }
</script>

<Router>
  <SyncDialog bind:this={dialog} {syncStatus} />
</Router>
