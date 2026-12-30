<script module lang="ts">
  import {fn} from 'storybook/test';
  import type {ICombinedProjectsService} from '$lib/dotnet-types/generated-types/FwLiteShared/Projects/ICombinedProjectsService';

  // Never finishes: the dialog would leave the story when it does
  export const createProject = fn<ICombinedProjectsService['createProject']>(() => new Promise(() => {}));
</script>

<script lang="ts">
  import {onMount} from 'svelte';
  import {Button} from '$lib/components/ui/button';
  import {DotnetService} from '$lib/dotnet-types';
  import {useProjectsService} from '$lib/services/service-provider';
  import {searchDemoLanguages} from '$project/demo/demo-languages';
  import NewDictionaryDialog from '../../home/new-dictionary/NewDictionaryDialog.svelte';

  createProject.mockClear();
  window.lexbox.ServiceProvider.setService(DotnetService.CombinedProjectsService, {
    ...useProjectsService(),
    createProject,
    searchLanguages: query => Promise.resolve(searchDemoLanguages(query)),
    knownLexboxAccount: () => Promise.resolve(undefined),
  });

  let dialog = $state<NewDictionaryDialog>();
  onMount(() => dialog?.openDialog());
</script>

<Button variant="outline" onclick={() => dialog?.openDialog()}>Open new dictionary dialog</Button>
<NewDictionaryDialog bind:this={dialog} />
