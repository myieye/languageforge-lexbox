<script lang="ts">
  import type {Snippet} from 'svelte';
  import DialogsProvider from '$lib/DialogsProvider.svelte';
  import {initEntryAutosave} from '$lib/entry-editor/entry-autosave.svelte';
  import {initImageService} from '$lib/entry-editor/field-editors/image-service.svelte';

  let {children}: {children: Snippet} = $props();

  // Entry-scoped image cache (same as EntryEditor); uses InMemoryDemoApi from FWLiteDecorator.
  initImageService();
  // for the new-entry dialog
  initEntryAutosave();
</script>

<DialogsProvider />
{@render children()}
