<script lang="ts">
  import {resource} from 'runed';
  import {useMiniLcmApi} from '$lib/services/service-provider';
  import EntryEditor from '$lib/entry-editor/object-editors/EntryEditor.svelte';
  import type {IEntry, IPicture} from '$lib/dotnet-types';
  import {copy} from '$lib/entry-editor/copy';
  import {useEntryAutosave, useWarnIfUnsaved} from '$lib/entry-editor/entry-autosave.svelte';
  import {mergeEdit, same, type Edit} from '$lib/entry-editor/merge-edit';
  import UnsavedAlert from '$lib/entry-editor/UnsavedAlert.svelte';
  import {useIdleService} from '$lib/services/idle-service.svelte';
  import {useBackHandler} from '$lib/utils/back-handler.svelte';
  import type {ReadonlyDeep} from 'type-fest';
  import * as Dialog from '$lib/components/ui/dialog';
  import {Button} from '$lib/components/ui/button';
  import {useViewService} from '$lib/views/view-service.svelte';
  import RootFields from '$lib/views/RootFields.svelte';
  import {pt} from '$lib/views/view-text';
  import {t} from 'svelte-i18n-lingui';
  import {AppNotification} from '$lib/notifications/notifications';

  const api = useMiniLcmApi();
  const viewService = useViewService();
  let entryLabel = $derived(pt($t`Entry`, $t`Word`, viewService.currentView));
  let {
    entryId,
    open = $bindable(false),
    mode = 'edit',
  }: {
    entryId?: string,
    open: boolean,
    /** 'view' opens read-only with an Edit button; 'edit' opens editable (default). */
    mode?: 'view' | 'edit',
  } = $props();
  // Own the mode internally so the in-dialog Edit button can flip it; reset to the requested mode
  // whenever the dialog (re)opens.
  let currentMode = $state<'view' | 'edit'>('edit');
  $effect(() => {
    if (open) currentMode = mode;
  });
  const autosave = useEntryAutosave();
  const warnIfUnsaved = useWarnIfUnsaved();
  let loaded: ReadonlyDeep<IEntry> | undefined;
  /** The entry with what was saved here */
  let saved: ReadonlyDeep<IEntry> | undefined;
  /** The pictures of the meanings that are deleted here. Pictures are saved at once, so `saved` doesn't have them all. */
  let deletedPictures: Record<string, IPicture[]> = {};
  // Again for each opening, as it may have changed since
  let entryResource = resource([() => entryId, () => open], async ([entryId, open], _previous, {signal}) => {
    loaded = saved = undefined;
    deletedPictures = {};
    if (!entryId || !open) return undefined;
    const current = await api.getEntry(entryId);
    signal.throwIfAborted();
    loaded = saved = autosave.withUnsaved(entryId, current);
    return loaded && (copy(loaded));
  });
  $effect(() => {
    if (entryResource.error) {
      AppNotification.error('Failed to load entry', entryResource.error.message);
    }
  });
  let entry = $derived(entryResource.current);

  let editor = $state<EntryEditor>();

  function save() {
    if (!open || currentMode !== 'edit' || !entry || !saved) return;
    editor?.commitFields();
    const edited = $state.snapshot(entry);
    const before = {...saved, senses: saved.senses.map(s => deletedPictures[s.id] ? {...s, pictures: deletedPictures[s.id]} : s)};
    if (!same(saved, edited)) autosave.save(before, edited, {onlyIfUnchanged: true}); // it doesn't show what changed elsewhere
    saved = edited;
  }
  useIdleService().onLeaving(save);

  function close() {
    save();
    if (entry) warnIfUnsaved(entry);
    open = false;
  }

  function cancel() {
    // saved when the page was hidden
    if (saved && loaded && !same(saved, loaded)) void undo({before: saved, after: loaded});
    open = false;
  }

  async function undo({before, after}: Edit<ReadonlyDeep<IEntry>>) {
    if (autosave.hasUnsaved(after.id)) return autosave.save(before, after, {onlyIfUnchanged: true});
    // only where nobody changed it since
    const current: ReadonlyDeep<IEntry> | undefined = await api.getEntry(after.id);
    if (current) autosave.save(current, mergeEdit(before, after, current).merged, {onlyIfUnchanged: true});
  }

  useBackHandler({addToStack: () => open, onBack: close, key: 'edit-entry-dialog'});
</script>
<Dialog.Root bind:open={() => open, (value) => { if (!value) close(); }}>
  <Dialog.DialogContent>
    <Dialog.DialogHeader>
      <Dialog.DialogTitle>
        {currentMode === 'view' ? $t`View ${entryLabel}` : $t`Update ${entryLabel}`}
      </Dialog.DialogTitle>
    </Dialog.DialogHeader>
    <UnsavedAlert />
    {#if entryResource.loading}
      Loading...
    {:else if entry}
      <!--
      RootFields, so that the user is not limited to the fields of a potentially selected custom-view.
      Custom-views should perhaps be scoped to the browse-view. I'm not sure.
      -->
      <RootFields>
        <EntryEditor bind:this={editor} autofocus={currentMode === 'edit'} modalMode readonly={currentMode === 'view'} bind:entry canAddSense={false} canAddExample={false}
        ondelete={({sense, example}) => {
          if (sense && !example) deletedPictures[sense.id] = $state.snapshot(sense.pictures);
        }}/>
      </RootFields>
    {/if}
    <Dialog.DialogFooter>
      {#if currentMode === 'view'}
        <Button onclick={() => open = false} variant="secondary">{$t`Close`}</Button>
        <Button icon="i-mdi-pencil" onclick={() => currentMode = 'edit'} disabled={!entry || entryResource.loading}>{$t`Edit`}</Button>
      {:else}
        <Button onclick={cancel} variant="secondary">{$t`Cancel`}</Button>
        <Button onclick={close} disabled={!entry || entryResource.loading}>
          {$t`Update ${entryLabel}`}
        </Button>
      {/if}
    </Dialog.DialogFooter>
  </Dialog.DialogContent>
</Dialog.Root>
