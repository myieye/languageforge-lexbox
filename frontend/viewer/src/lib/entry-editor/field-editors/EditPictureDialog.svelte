<script lang="ts">
  import type {IPicture, IRichMultiString} from '$lib/dotnet-types';
  import * as Dialog from '$lib/components/ui/dialog';
  import * as Editor from '$lib/components/editor';
  import SpecialLetterRow from '$lib/special-letters/SpecialLetterRow.svelte';
  import {RichMultiWsInput} from '$lib/components/field-editors';
  import {Button} from '$lib/components/ui/button';
  import PictureImage from './PictureImage.svelte';
  import {ACCEPTED_PICTURE_TYPES} from './picture-formats';
  import {downloadPictureFile, mergePicture} from './picture-actions';
  import {gt, t} from 'svelte-i18n-lingui';
  import {useMiniLcmApi} from '$lib/services/service-provider';
  import {AppNotification} from '$lib/notifications/notifications';
  import {useWritingSystemService} from '$project/data';
  import {useBackHandler} from '$lib/utils/back-handler.svelte';
  import {useIdleService} from '$lib/services/idle-service.svelte';
  import {useDrafts} from '../drafts.svelte';
  import {changedTexts, mergeEdit, same, type Edit} from '../merge-edit';
  import {watch} from 'runed';
  import {onDestroy} from 'svelte';

  type Props = {
    open: boolean;
    picture: IPicture;
    /** What an unfinished caption is kept by */
    draftId: string;
    /** When true the dialog is adding a not-yet-saved picture: title becomes "Add Picture" and the
        Download/Delete buttons are hidden. */
    isNew?: boolean;
    /** Uploads a replacement file and returns its mediaUri (or null if rejected). Does NOT touch
        the model — the new image is only previewed until Submit. */
    onUploadReplacement: (file: File) => Promise<string | null>;
    /** Applies the buffered edits (caption + replaced image). Returns whether the submit succeeded,
        i.e. whether the dialog may close (a new-picture upload can fail and must stay open). */
    onSubmit: (after: IPicture) => boolean | Promise<boolean>;
    /** Deletes the picture immediately (has its own confirmation); independent of Submit. Returns a
        promise that resolves once the delete — or its cancellation — has settled. */
    onDelete: () => Promise<void>;
    /** The dialog went away while it was open, with the texts typed in it */
    onRemoved: (texts: string[]) => void;
  };
  let {open = $bindable(false), picture, draftId, isNew = false, onUploadReplacement, onSubmit, onDelete, onRemoved}: Props = $props();

  useBackHandler({addToStack: () => open, onBack: close, key: 'edit-picture-dialog'});
  const writingSystemService = useWritingSystemService();
  const api = useMiniLcmApi();

  const drafts = useDrafts<Edit<IRichMultiString>>('picture');
  let captionAtOpen: IRichMultiString = {};
  let mediaUriAtOpen = '';
  let editor = $state<Editor.Root>();

  // Buffered, local edits. Nothing here reaches the model until Submit. Cancel discards them; closing the
  // dialog in another way keeps the caption for the next time.
  let caption = $state<IRichMultiString>({});
  let mediaUri = $state('');
  watch(
    () => open,
    () => {
      if (!open) return;
      const current = $state.snapshot(picture.caption ?? {});
      const draft = drafts.get(draftId);
      const {merged, conflicts} = draft ? mergeEdit(draft.before, draft.after, current) : {merged: current, conflicts: []};
      captionAtOpen = current;
      caption = structuredClone(merged);
      mediaUri = mediaUriAtOpen = picture.mediaUri;
      if (conflicts.length) {
        const text = conflicts.flatMap((c) => c.texts).join('\n');
        AppNotification.error(gt`Some of your last changes to "${gt`Caption`}" were not saved`, text, text);
        drafts.delete(draftId);
      }
    },
  );

  function keepCaption() {
    if (!open) return;
    editor?.commitFields();
    const after = $state.snapshot(caption);
    if (same(captionAtOpen, after)) drafts.delete(draftId);
    else drafts.set(draftId, {before: captionAtOpen, after});
  }
  useIdleService().onLeaving(keepCaption);
  onDestroy(() => {
    if (!open) return;
    keepCaption();
    onRemoved(changedTexts(captionAtOpen, $state.snapshot(caption), true));
  });

  function close() {
    keepCaption();
    open = false;
  }

  function discard() {
    drafts.delete(draftId);
    open = false;
  }

  // Preview reflects the buffered image (updates when a replacement is chosen, before Submit).
  const preview = $derived<IPicture>({...picture, caption, mediaUri});

  let uploading = $state(false);

  // Guards the delete flow against re-entry: a fast double-click could otherwise fire onDelete twice
  // before the confirmation prompt's modal overlay blocks the button, causing a duplicate prompt /
  // concurrent delete. Held until onDelete (delete or its cancellation) resolves.
  let deleting = $state(false);
  async function deletePicture() {
    if (deleting) return;
    deleting = true;
    try {
      await onDelete();
    } finally {
      deleting = false;
    }
  }

  let downloading = $state(false);
  async function downloadPicture() {
    if (downloading) return;
    downloading = true;
    try {
      const result = await downloadPictureFile(api, mediaUri);
      if (!result.success) {
        AppNotification.display(result.errorMessage ?? $t`Unable to download the picture`, {type: 'error'});
      }
    } finally {
      downloading = false;
    }
  }

  let fileInputElement = $state<HTMLInputElement>();
  async function onFileSelected(event: Event) {
    const target = event.target as HTMLInputElement;
    const file = target.files?.[0];
    // Reset so picking the same file again re-triggers `change`.
    target.value = '';
    if (!file) return;
    uploading = true;
    // The draft of a new picture is kept by its file, so it would stay behind
    drafts.delete(draftId);
    try {
      const uri = await onUploadReplacement(file);
      if (uri) mediaUri = uri;
    } finally {
      uploading = false;
    }
  }

  let submitting = $state(false);
  async function submit() {
    if (submitting) return;
    submitting = true;
    try {
      const before = {caption: captionAtOpen, mediaUri: mediaUriAtOpen};
      const ok = await onSubmit(mergePicture(before, {caption: $state.snapshot(caption), mediaUri}, $state.snapshot(picture)));
      if (ok) discard();
    } finally {
      submitting = false;
    }
  }
</script>

<Dialog.Root bind:open={() => open, (value) => { if (!value) close(); }}>
  <Dialog.DialogContent onOpenAutoFocus={(e) => e.preventDefault()}>
    <Dialog.DialogHeader>
      <Dialog.DialogTitle>{isNew ? $t`Add picture` : $t`Edit picture`}</Dialog.DialogTitle>
    </Dialog.DialogHeader>

    <!-- Picture at the top, centered in the dialog (shows the buffered replacement if any). -->
    <div class="flex justify-center">
      <PictureImage picture={preview} showCaption={false} />
    </div>

    <!-- Caption editor. Wrapped in the editor grid so RichMultiWsInput's subgrid rows lay out. -->
    <Editor.Root bind:this={editor}>
      <Editor.Grid>
        <Editor.Field.Root>
          <Editor.Field.Title name={$t`Caption`} />
          <Editor.Field.Body subGrid>
            <RichMultiWsInput bind:value={caption} readonly={submitting} writingSystems={writingSystemService.uniqueWritingSystems()} />
          </Editor.Field.Body>
        </Editor.Field.Root>
      </Editor.Grid>
      <SpecialLetterRow class="sticky -bottom-6 mt-2" />
    </Editor.Root>

    <Dialog.DialogFooter>
      {#if !isNew}
        <Button icon="i-mdi-download" variant="secondary" loading={downloading} disabled={uploading || downloading} onclick={() => downloadPicture()}>
          {$t`Download picture`}
        </Button>
      {/if}
      <Button icon="i-mdi-image-refresh" variant="secondary" loading={uploading} disabled={uploading || deleting || submitting} onclick={() => fileInputElement?.click()}>
        {$t`Replace picture`}
      </Button>
      {#if !isNew}
        <Button icon="i-mdi-delete" variant="destructive" loading={deleting} disabled={uploading || deleting} onclick={() => deletePicture()}>
          {$t`Delete picture`}
        </Button>
      {/if}
      <Button variant="secondary" disabled={submitting} onclick={discard}>
        {$t`Cancel`}
      </Button>
      <Button loading={submitting} disabled={uploading || deleting || submitting} onclick={() => submit()}>
        {isNew ? $t`Add picture` : $t`Save`}
      </Button>
    </Dialog.DialogFooter>

    <input bind:this={fileInputElement} type="file" accept={ACCEPTED_PICTURE_TYPES} onchange={onFileSelected} class="hidden" />
  </Dialog.DialogContent>
</Dialog.Root>
