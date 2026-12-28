<script lang="ts">
  import {untrack} from 'svelte';
  import type {IMiniLcmJsInvokable} from '$lib/dotnet-types';
  import {useProjectEventBus} from '$lib/services/event-bus';
  import {initProjectStorage} from '$lib/storage';
  import {initViewService} from '$lib/views/view-service.svelte';
  import {useWritingSystemService} from '$project/data';
  import {initProjectContext} from '$project/project-context.svelte';
  import {useDeletedNotice} from '../deleted-notice';
  import {watchOpenNotice} from '../open-notice';

  const {api}: {api: Partial<IMiniLcmJsInvokable>} = $props();

  // A FieldWorks project has no history service
  initProjectContext(untrack(() => ({
    api: {supportedFeatures: () => Promise.resolve({write: true}), ...api} as unknown as IMiniLcmJsInvokable,
    projectName: 'test-project',
    projectCode: 'test-project',
    projectType: 'fwdata',
  })));
  initProjectStorage('test-project');
  initViewService();
  // The word list has already loaded them
  if (untrack(() => api.getWritingSystems)) void useWritingSystemService().loaded;
  export const eventBus = useProjectEventBus();
  watchOpenNotice();
  export const notice = useDeletedNotice();
</script>
