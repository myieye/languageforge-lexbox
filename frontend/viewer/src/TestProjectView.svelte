<script lang="ts">
import ProjectView from './ProjectView.svelte';
import {InMemoryDemoApi} from '$project/demo/in-memory-demo-api';
import {bringBackDrafts} from '$lib/entry-editor/kept-drafts';
import {useProjectContext} from '$project/project-context.svelte';
import ProjectLoader from './ProjectLoader.svelte';

const projectName = InMemoryDemoApi.setup().projectName;
let loading = $state(true);
const draftsReady = bringBackDrafts(`crdt:${projectName}`, useProjectContext().projectData?.lastUserId);
</script>

<ProjectLoader {projectName} {loading}>
  {#await draftsReady then}
    <ProjectView onloaded={() => loading = false}></ProjectView>
  {/await}
</ProjectLoader>
