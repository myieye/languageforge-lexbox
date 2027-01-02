<script lang="ts">
  import {initViewService, useViewService} from '$lib/views/view-service.svelte';
  import {withReadOnlyOf} from './view-data';
  import type {Snippet} from 'svelte';

  let {children}: {children?: Snippet} = $props();

  const viewService = useViewService();
  const overrideService = initViewService({persist: false});

  $effect.pre(() => {
    const rootView = viewService.rootView;
    const currentView = viewService.currentView;
    // show all root fields, but keep the current view's writing-system selection and read-only fields
    overrideService.overrideView({
      ...currentView,
      entryFields: withReadOnlyOf(rootView.entryFields, currentView.entryFields),
      senseFields: withReadOnlyOf(rootView.senseFields, currentView.senseFields),
      exampleFields: withReadOnlyOf(rootView.exampleFields, currentView.exampleFields),
    });
  });
</script>

{@render children?.()}
