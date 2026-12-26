<script lang="ts">
  import {untrack} from 'svelte';
  import type {IMiniLcmJsInvokable} from '$lib/dotnet-types';
  import {initProjectStorage} from '$lib/storage';
  import {initViewService} from '$lib/views/view-service.svelte';
  import {initProjectContext} from '$project/project-context.svelte';
  import {useDeletedNotice} from '../deleted-notice';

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
  export const notice = useDeletedNotice();
</script>
