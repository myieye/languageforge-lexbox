<script lang="ts">
import {bringBackDrafts} from '$lib/entry-editor/kept-drafts';
import DemoProjectView from '$project/demo/DemoProjectView.svelte';
import {projectName} from '$project/demo/demo-project-name';
import {demoProjectData} from '$project/demo/in-memory-demo-api';
import ProjectLoader from './ProjectLoader.svelte';

let loading = $state(true);
// Before the demo is set up, as with a real project
const draftsReady = bringBackDrafts(`crdt:${projectName}`, demoProjectData()?.lastUserId);
</script>

<ProjectLoader {projectName} {loading}>
  {#await draftsReady then}
    <DemoProjectView onloaded={() => loading = false} />
  {/await}
</ProjectLoader>
