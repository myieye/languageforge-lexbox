<script lang="ts">
  import SpecialLetterRow from '$lib/special-letters/SpecialLetterRow.svelte';
  import {onDestroy} from 'svelte';
  import {resource, watch} from 'runed';
  import type {IEntry, IPicture} from '$lib/dotnet-types';
  import * as Alert from '$lib/components/ui/alert';
  import {Icon} from '$lib/components/ui/icon';
  import MergedEntryAlert from '$lib/merge/MergedEntryAlert.svelte';
  import {findMergedInto, useMergeUndo} from '$lib/merge/merge-undo.svelte';
  import {useProjectEventBus} from '$lib/services/event-bus';
  import {useMiniLcmApi} from '$lib/services/service-provider';
  import EntryEditor from '$lib/entry-editor/object-editors/EntryEditor.svelte';
  import {copy} from '$lib/entry-editor/copy';
  import {useEntryAutosave, useNotifyNotSaved, useWarnIfUnsaved} from '$lib/entry-editor/entry-autosave.svelte';
  import {changedTexts, mergeEdit, same, type Edit} from '$lib/entry-editor/merge-edit';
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
  const mergeUndo = useMergeUndo();
  let entryLabel = $derived(pt($t`entry`, $t`word`, viewService.currentView));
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
  const notifyNotSaved = useNotifyNotSaved();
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

  // Another window or a sync can take the word away while this is open. Then nothing is saved to it any more.
  let gone = $state(false);
  let mergedInto = $state.raw<{entry?: IEntry}>();
  /** The texts of an edit that can't be saved any more */
  let unsaved = $state<string[]>();
  watch([() => entryId, () => open], () => {
    gone = false;
    mergedInto = undefined;
  });
  useProjectEventBus().onEntriesChanged(({changedEntryIds, deletedEntryIds}) => {
    if (!open || !entryId || ![...changedEntryIds, ...deletedEntryIds].includes(entryId)) return;
    void checkExists(entryId);
  });
  async function undoMerge() {
    if (entryId) await mergeUndo.undo(entryId);
  }
  async function checkExists(id: string) {
    const exists = !!await api.getEntry(id);
    const merged = exists ? undefined : await findMergedInto(api, id);
    if (id !== entryId) return;
    gone = !exists;
    mergedInto = merged;
    if (!gone) return;
    editor?.commitFields();
    const edited = $state.snapshot(entry);
    unsaved = currentMode === 'edit' && edited && saved && !same(saved, edited) ? changedTexts(saved, edited) : undefined;
  }

  let editor = $state<EntryEditor>();

  function save() {
    // After "Undo merge" it can be saved again
    if (!open || currentMode !== 'edit' || !entry || !saved || mergedInto) return;
    editor?.commitFields();
    const edited = $state.snapshot(entry);
    const before = {...saved, senses: saved.senses.map(s => deletedPictures[s.id] ? {...s, pictures: deletedPictures[s.id]} : s)};
    if (!same(saved, edited)) autosave.save(before, edited, {onlyIfUnchanged: true}); // it doesn't show what changed elsewhere
    saved = edited;
  }
  useIdleService().onLeaving(save);

  function saveOrName() {
    save();
    if (!open || !mergedInto || !entry || !saved) return;
    const edited = $state.snapshot(entry);
    const texts = changedTexts(saved, edited);
    if (texts.length) notifyNotSaved(edited, texts);
  }
  onDestroy(saveOrName); // e.g. it was opened beside a list, and the device is turned

  function close() {
    saveOrName();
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
        {currentMode === 'view' ? $t`View ${entryLabel}` : pt($t`Edit entry`, $t`Edit word`, viewService.currentView)}
      </Dialog.DialogTitle>
    </Dialog.DialogHeader>
    <UnsavedAlert />
    {#if entryResource.loading}
      Loading...
    {:else if entry}
      {#if mergedInto}
        <MergedEntryAlert mergedId={entryId!} into={mergedInto.entry} {unsaved} onundo={undoMerge} />
      {:else if gone}
        <Alert.Root variant="destructive">
          <Icon icon="i-mdi-alert-circle" />
          <Alert.Description>{$t`This ${entryLabel} was deleted`}</Alert.Description>
        </Alert.Root>
      {/if}
      <!--
      RootFields, so that the user is not limited to the fields of a potentially selected custom-view.
      Custom-views should perhaps be scoped to the browse-view. I'm not sure.
      -->
      <div class="min-w-0">
        <RootFields>
          <EntryEditor bind:this={editor} autofocus={currentMode === 'edit'} modalMode readonly={currentMode === 'view' || gone} bind:entry canAddSense={false} canAddExample={false}
            ondelete={({sense, example}) => {
              if (sense && !example) deletedPictures[sense.id] = $state.snapshot(sense.pictures);
            }}/>
        </RootFields>
        <SpecialLetterRow class="sticky -bottom-6" />
      </div>
    {/if}
    <Dialog.DialogFooter>
      {#if currentMode === 'view'}
        <Button onclick={() => open = false} variant="secondary">{$t`Close`}</Button>
        <Button icon="i-mdi-pencil" onclick={() => currentMode = 'edit'} disabled={!entry || entryResource.loading}>{$t`Edit`}</Button>
      {:else}
        <Button onclick={cancel} variant="secondary">{$t`Cancel`}</Button>
        <Button onclick={close} disabled={gone || !entry || entryResource.loading}>
          {$t`Save`}
        </Button>
      {/if}
    </Dialog.DialogFooter>
  </Dialog.DialogContent>
</Dialog.Root>
