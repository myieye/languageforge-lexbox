<script lang="ts">
  import * as Sidebar from '$lib/components/ui/sidebar';
  import ProjectSidebar from './project/ProjectSidebar.svelte';
  import BrowseView from './project/browse/BrowseView.svelte';
  import ReversalView from './project/reversal/ReversalView.svelte';
  import TasksView from './project/tasks/TasksView.svelte';
  import AddWordsView from './project/add-words/AddWordsView.svelte';
  import {useAddedWords} from './project/add-words/added-words.svelte';
  import DashboardView from './project/dashboard/DashboardView.svelte';
  import {initViewService} from '$lib/views/view-service.svelte';
  import {initEntryAutosave} from '$lib/entry-editor/entry-autosave.svelte';
  import DialogsProvider from '$lib/DialogsProvider.svelte';
  import {navigate, Route, useLocation, useRouter} from 'svelte-routing';
  import ActivityView from '$lib/activity/ActivityView.svelte';
  import PluginsView from '$lib/plugins/PluginsView.svelte';
  import PluginRunView from '$lib/plugins/PluginRunView.svelte';
  import PluginStudioView from '$lib/plugins/studio/PluginStudioView.svelte';
  import {AppNotification} from '$lib/notifications/notifications';
  import type {HTMLAttributes} from 'svelte/elements';
  import {useIdleService} from '$lib/services/idle-service.svelte';
  import {useFeatures} from '$lib/services/feature-service';
  import {useProjectEventBus} from '$lib/services/event-bus';
  import {useAudioSetupService, usePartsOfSpeech} from '$project/data';
  import {useProjectContext} from '$project/project-context.svelte';
  import {watchOpenNotice} from '$lib/restore/open-notice';
  import {watchLateEdits} from '$lib/merge/late-edits-notice';
  import DuplicatesView from '$lib/merge/DuplicatesView.svelte';
  import MergeView from '$lib/merge/MergeView.svelte';
  import MediaManagerView from '$lib/media-manager/MediaManagerView.svelte';
  import {onMount, untrack} from 'svelte';
  import WritingSystemFonts from '$lib/writing-system/WritingSystemFonts.svelte';
  import {useAppStorage} from '$lib/storage';
  import {isFrameInThisDocument} from '$lib/utils/window-messages';

  const {
    onloaded,
    ...rest
  }: {
    onloaded: (loaded: boolean) => void;
  } & HTMLAttributes<HTMLDivElement> = $props();

  const viewService = initViewService();
  initEntryAutosave();
  const features = useFeatures();
  const projectContext = useProjectContext();
  const addedWords = useAddedWords();
  $effect(() => {
    const {current} = addedWords;
    if (projectContext.maybeApi) untrack(() => void current.start());
  });
  // Entries take the names of their parts of speech from this list, and others may have renamed some
  const partsOfSpeech = usePartsOfSpeech();
  const projectEventBus = useProjectEventBus();
  projectEventBus.onSync(() => void partsOfSpeech.refetch());
  projectEventBus.onPartsOfSpeechChanged(() => void partsOfSpeech.refetch());

  // Load idle service into component context for inputs to use
  // eslint-disable-next-line @typescript-eslint/no-unused-vars
  const _idleService = useIdleService();

  // e.g. a manager turned on audio
  const audioSetup = useAudioSetupService();
  projectEventBus.onWritingSystemsChanged(() => void audioSetup.refetch());

  // Only the project, never the word: a title is also shown in the taskbar, in shared screens and in the history of the browser
  $effect(() => {
    if (projectContext.maybeApi) document.title = `${projectContext.projectName} - FieldWorks Lite`;
  });

  onMount(() => {
    onloaded(true);
  });
  watchOpenNotice();
  watchLateEdits();
  const {sidebarOpen} = useAppStorage();
  const {base} = useRouter();
  const location = useLocation();

  type FwLiteEvent = {type: 'notification', message: string};

  // eslint-disable-next-line @typescript-eslint/no-explicit-any
  function isFwLiteMessage(data: any): data is FwLiteEvent {
    return typeof data ==='object' && data.type === 'notification' && typeof data.message === 'string' && data.message.length > 0 ;
  }

  //listening to messages from paratext; a plugin frame must not be able to post one
  function onMessage(event: MessageEvent) {
    if (!isFrameInThisDocument(event.source) && isFwLiteMessage(event.data)) {
      AppNotification.display(event.data.message, { timeout: 'long' });
    }
  }
</script>
<svelte:window onmessage={onMessage}/>
<WritingSystemFonts/>
<DialogsProvider/>
<div class="h-screen flex PortalTarget overflow-hidden shadcn-root" {...rest}>
  <Sidebar.Provider bind:open={() => sidebarOpen.current !== 'false', (open) => void sidebarOpen.set(String(open))}>
    <ProjectSidebar/>
    <Sidebar.Inset class="flex-1 relative">
      <Route path="/browse">
        <BrowseView/>
      </Route>
      <Route path="/reversal">
        {#if viewService.ready}<ReversalView/>{/if}
      </Route>
      <Route path="/tasks">
        {#if features.write}
          {#if viewService.ready}<TasksView/>{/if}
        {:else if projectContext.featuresLoaded}
          {setTimeout(() => navigate(`${$base.uri}/browse`, {replace: true}))}
        {/if}
      </Route>
      <Route path="/add-words">
        {#if features.write}
          {#key addedWords.current}<AddWordsView/>{/key}
        {:else if projectContext.featuresLoaded}
          {setTimeout(() => navigate(`${$base.uri}/browse`, {replace: true}))}
        {/if}
      </Route>
      <Route path="/dashboard">
        {#if viewService.ready}<DashboardView/>{/if}
      </Route>
      {#if features.mergeEntries}
        <Route path="/merge">
          {#if viewService.ready}<MergeView/>{/if}
        </Route>
        <Route path="/duplicates">
          {#if viewService.ready}<DuplicatesView/>{/if}
        </Route>
      {/if}
      <Route path="/activity">
        {#if viewService.ready}<ActivityView />{/if}
      </Route>
      {#if features.plugins}
        <Route path="/plugins">
          <PluginsView />
        </Route>
        <!-- The studio checks the manager role itself, so a stale link explains instead of 404ing. -->
        <Route path="/plugins/new">
          <PluginStudioView mode="new" />
        </Route>
        <Route path="/plugins/examples/:key" let:params>
          {#key params.key}
            <PluginStudioView mode="example" exampleKey={params.key} />
          {/key}
        </Route>
        <Route path="/plugins/:id/edit" let:params>
          {#key params.id}
            <PluginStudioView mode="edit" pluginId={params.id} />
          {/key}
        </Route>
        <Route path="/plugins/:id" let:params>
          <!-- Key includes the query so relaunching the SAME plugin from a different entry restarts
               it with the new launch context (a running plugin can't be handed a new context). -->
          {#key `${params.id}${$location.search}`}
            <PluginRunView pluginId={params.id} />
          {/key}
        </Route>
      {/if}
      <Route path="/media-manager">
        <MediaManagerView/>
      </Route>
      <Route path="/">
        {setTimeout(() => navigate(`${$base.uri}/browse`, {replace: true}))}
      </Route>
      <Route path="/*">
        Unknown route
      </Route>
    </Sidebar.Inset>
  </Sidebar.Provider>
</div>
