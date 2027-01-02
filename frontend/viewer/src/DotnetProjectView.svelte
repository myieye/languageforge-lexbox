<script lang="ts">
  import ProjectView from './ProjectView.svelte';
  import {markFirstScreenReady} from '$lib/first-screen';
  import {onDestroy, onMount, tick, untrack} from 'svelte';
  import {DotnetService} from '$lib/dotnet-types';
  import {useProjectServicesProvider} from '$lib/services/service-provider';
  import {wrapInProxy} from '$lib/services/service-provider-dotnet';
  import type {IProjectScope} from '$lib/dotnet-types/generated-types/FwLiteShared/Services/IProjectScope';
  import type {
    IHistoryServiceJsInvokable
  } from '$lib/dotnet-types/generated-types/FwLiteShared/Services/IHistoryServiceJsInvokable';
  import type {
    ISyncServiceJsInvokable
  } from '$lib/dotnet-types/generated-types/FwLiteShared/Services/ISyncServiceJsInvokable';
  import {initProjectContext} from '$project/project-context.svelte';
  import {bringBackDrafts} from '$lib/entry-editor/kept-drafts';
  import {forgetDeletion, forgetUnsavedOnDevice} from '$lib/open-project/unsaved-on-device';
  import {initProjectStorage} from '$lib/storage';
  import {useEventBus} from '$lib/services/event-bus';
  import type {IMediaFilesServiceJsInvokable} from '$lib/dotnet-types/generated-types/FwLiteShared/Services/IMediaFilesServiceJsInvokable';
  import {AppNotification, type LoadingNotification} from '$lib/notifications/notifications';
  import {t} from 'svelte-i18n-lingui';
  import {navigate} from 'svelte-routing';
  import {Button} from '$lib/components/ui/button';
  import {Icon} from '$lib/components/ui/icon';

  const projectServicesProvider = useProjectServicesProvider();

  const {code: _code, type: projectType, paratext = false}: {
    code: string; // Code for CRDTs, project-name for FWData
    type: 'fwdata' | 'crdt';
    paratext?: boolean;
  } = $props();
  const projectContext = initProjectContext();
  const code = untrack(() => _code);
  projectContext.projectCode = code;
  projectContext.projectType = untrack(() => projectType);
  projectContext.inParatext = untrack(() => paratext);
  // Before openCrdtProject (below): opening triggers a sync that can change the role.
  projectContext.watchProjectRole(useEventBus());

  initProjectStorage(code);


  let projectScope: IProjectScope;
  let serviceLoaded = $state(false);
  // e.g. the saved last page points at a project that was deleted, or another window deletes it while it's open here
  let notFound = $state(false);
  let destroyed = false;
  let deleted = false;
  if (untrack(() => projectType) === 'crdt') onDestroy(useEventBus().onProjectDeleted(code, () => {
    // The editor saves unsaved text when it closes, which would only show a database error over the "not found" screen
    deleted = true;
    notFound = true;
    // Another window can't see what is kept in this one. After the views are gone, as they keep it when they close or a tick later.
    void tick().then(tick).then(() => forgetUnsavedOnDevice('crdt', code));
  }));
  let endOpeningNotice: (() => void) | undefined;
  // Not in onMount: rendering the project view first keeps a slow device busy, and .NET can open the project meanwhile
  const opening = untrack(() => projectType) === 'crdt'
    ? projectServicesProvider.openCrdtProject(code)
    : projectServicesProvider.openFwDataProject(code);
  onMount(async () => {
    console.debug('ProjectView mounted');
    //the project view has its own loading UI
    markFirstScreenReady();
    let openedScope: IProjectScope | undefined;
    if (projectType === 'crdt') {
      endOpeningNotice = showOpeningNotice();
      try {
        openedScope = await opening;
      } finally {
        endOpeningNotice();
      }
    } else {
      openedScope = await opening;
    }
    if (!openedScope) {
      notFound = true;
      return;
    }
    projectScope = openedScope;
    if (projectType === 'crdt') forgetDeletion(code);
    await bringBackDrafts(`${projectType}:${code}`, projectScope.projectData?.lastUserId);
    if (destroyed) {
      cleanup();
      return;
    }
    let historyService: IHistoryServiceJsInvokable | undefined = undefined;
    if (projectScope.historyService) {
      historyService = wrapInProxy(projectScope.historyService, DotnetService.HistoryService, () => deleted);
    }
    let syncService: ISyncServiceJsInvokable | undefined = undefined;
    if (projectScope.syncService) {
      syncService = wrapInProxy(projectScope.syncService, DotnetService.SyncService, () => deleted);
    }
    let mediaFilesService: IMediaFilesServiceJsInvokable | undefined = undefined;
    if (projectScope.mediaFilesService) {
      mediaFilesService = wrapInProxy(projectScope.mediaFilesService, DotnetService.MediaFilesService, () => deleted);
    }
    const api = wrapInProxy(projectScope.miniLcm, DotnetService.MiniLcmApi, () => deleted);
    projectContext.setup({
      api,
      historyService,
      syncService,
      mediaFilesService,
      projectName: projectScope.projectName || code,
      projectCode: code,
      projectType,
      server: projectScope.server,
      projectData: projectScope.projectData
    });
    serviceLoaded = true;
  });
  onDestroy(() => {
    destroyed = true;
    endOpeningNotice?.();
    if (serviceLoaded) {
      cleanup();
    }
  });

  // Opening can rebuild the whole project after an update, which can look stuck without an explanation
  function showOpeningNotice(): () => void {
    let notice: LoadingNotification | undefined;
    const noticeTimer = setTimeout(() => notice = AppNotification.loading($t`Opening project...`), 1500);
    const slowTimer = setTimeout(() => notice?.update($t`Still opening the project...`,
      $t`Making sure the project is up to date can take a few minutes. Please keep the app open.`), 8000);
    return () => {
      clearTimeout(noticeTimer);
      clearTimeout(slowTimer);
      notice?.dismiss();
      notice = undefined;
    };
  }

  function cleanup() {
    setTimeout(() => {
      if (projectScope.cleanup)
        void projectServicesProvider.disposeService(projectScope.cleanup);
    }, 1000);
  }
</script>


{#if notFound}
  <div class="h-full grid place-items-center p-4">
    <div class="text-center space-y-3 max-w-md">
      <Icon icon="i-mdi-book-cancel-outline" class="size-10 text-muted-foreground" />
      <div class="font-medium">{$t`Project not found`}</div>
      <p class="text-sm text-muted-foreground">{$t`It may have been deleted from this device.`}</p>
      {#if !paratext}
        <Button variant="outline" onclick={() => navigate('/')}>{$t`Go to home screen`}</Button>
      {/if}
    </div>
  </div>
{:else}
  <ProjectView data-paratext={paratext}/>
{/if}


