<script lang="ts">
  import {Router} from 'svelte-routing';
  import {untrack} from 'svelte';
  import type {IMiniLcmJsInvokable} from '$lib/dotnet-types';
  import type {IHistoryServiceJsInvokable} from '$lib/dotnet-types/generated-types/FwLiteShared/Services/IHistoryServiceJsInvokable';
  import {initProjectStorage} from '$lib/storage';
  import {initViewService} from '$lib/views/view-service.svelte';
  import {initProjectContext} from '$project/project-context.svelte';
  import DeletedEntryAlert from '../DeletedEntryAlert.svelte';
  import RestoreEntryButton from '../RestoreEntryButton.svelte';

  const {restoreEntry, write, deletionSynced, projectType}: {
    restoreEntry: IHistoryServiceJsInvokable['restoreEntry'];
    write: boolean;
    deletionSynced: boolean;
    projectType: 'crdt' | 'fwdata';
  } = $props();

  initProjectContext(untrack(() => ({
    api: {supportedFeatures: () => Promise.resolve({write})} as unknown as IMiniLcmJsInvokable,
    historyService: {restoreEntry} as unknown as IHistoryServiceJsInvokable,
    projectName: 'test-project',
    projectCode: 'test-project',
    projectType,
  })));
  initProjectStorage('test-project');
  initViewService();
</script>

<Router basepath="/project/test">
  <DeletedEntryAlert {deletionSynced} restore={async () => { await restoreEntry('alert'); }} />
  <RestoreEntryButton entryId="entry-id" headword="apple" />
</Router>
