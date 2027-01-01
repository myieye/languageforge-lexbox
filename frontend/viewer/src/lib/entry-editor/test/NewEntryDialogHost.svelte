<script lang="ts">
  import {InMemoryDemoApi} from '$project/demo/in-memory-demo-api';
  import {useWritingSystemService} from '$project/data';
  import {initViewService} from '$lib/views/view-service.svelte';
  import {initEntryAutosave} from '../entry-autosave.svelte';
  import NewEntryDialog from '../NewEntryDialog.svelte';

  InMemoryDemoApi.setup();
  initViewService();
  initEntryAutosave();
  const writingSystems = useWritingSystemService();
</script>

<!-- When a project is opened, the writing systems come later than the dialog -->
{#if writingSystems.loaded}
  <NewEntryDialog />
  <p>mounted</p>
{/if}
