<script lang="ts">
  import {untrack} from 'svelte';

  import {SidebarProvider} from '$lib/components/ui/sidebar';
  import type {IMiniLcmJsInvokable} from '$lib/dotnet-types';
  import type {IMediaFilesServiceJsInvokable} from '$lib/dotnet-types/generated-types/FwLiteShared/Services/IMediaFilesServiceJsInvokable';
  import {initProjectContext} from '$project/project-context.svelte';
  import MediaManagerView from '../MediaManagerView.svelte';

  const {mediaFilesService}: {mediaFilesService: IMediaFilesServiceJsInvokable} = $props();

  initProjectContext({
    api: {supportedFeatures: () => Promise.resolve({})} as unknown as IMiniLcmJsInvokable,
    projectName: 'test-project',
    projectCode: 'test-project',
    mediaFilesService: untrack(() => mediaFilesService),
  });
</script>

<SidebarProvider>
  <MediaManagerView />
</SidebarProvider>
