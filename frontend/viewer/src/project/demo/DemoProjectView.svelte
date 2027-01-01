<script lang="ts">
  import ProjectView from '../../ProjectView.svelte';
  import {InMemoryDemoApi} from './in-memory-demo-api';

  const {onloaded}: {onloaded: () => void} = $props();
  InMemoryDemoApi.setup();
</script>

<ProjectView {onloaded} />
