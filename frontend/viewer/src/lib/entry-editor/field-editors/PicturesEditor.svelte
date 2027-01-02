<script lang="ts">
  import type {IPicture} from '$lib/dotnet-types';
  import {UploadFileResult} from '$lib/dotnet-types/generated-types/MiniLcm/Media/UploadFileResult';
  import {Button} from '$lib/components/ui/button';
  import PictureImage from './PictureImage.svelte';
  import EditPictureDialog from './EditPictureDialog.svelte';
  import PictureViewerDialog from './PictureViewerDialog.svelte';
  import {
    ACCEPTED_PICTURE_TYPES,
    generatedPictureFilename,
    isLosslessImage,
    isSupportedImageType,
    pictureExtension,
    uniqueUploadFilename,
  } from './picture-formats';
  import {downloadPictureFile, mergePicture, notifyCaptionNotSaved, notifyMeaningDeleted, type PictureContent} from './picture-actions';
  import {useDrafts} from '../drafts.svelte';
  import {useImageService} from './image-service.svelte';
  import {useViewService} from '$lib/views/view-service.svelte';
  import {t} from 'svelte-i18n-lingui';
  import {ConnectionLostError, unlessConnectionLost} from '$lib/services/backend-connection';
  import {useSaveOwnPart} from '../own-part-saves';
  import {useMiniLcmApi} from '$lib/services/service-provider';
  import {useDialogsService} from '$lib/services/dialogs-service';
  import {AppNotification} from '$lib/notifications/notifications';
  import {randomId} from '$lib/utils';
  import {deletionNote} from '../deletion-note';
  import {useFeatures} from '$lib/services/feature-service';
  import {usePlatformFeaturesService} from '$lib/services/platform-features-service';
  import {useFieldReadonly} from '$lib/components/editor/field/field-root.svelte';
  import ReadonlyField from '$lib/components/field-editors/readonly-field.svelte';

  type Props = {
    pictures: IPicture[];
    entryId: string;
    senseId: string;
    readonly?: boolean;
  };
  let {pictures = $bindable(), entryId, senseId, readonly: ownReadonly = false}: Props = $props();

  const fieldReadonly = useFieldReadonly(() => ownReadonly);
  const readonly = $derived(fieldReadonly.current);

  const api = useMiniLcmApi();
  const viewService = useViewService();
  const features = useFeatures();
  const dialogsService = useDialogsService();
  const platformFeatures = usePlatformFeaturesService();
  const imageService = useImageService();
  const saveOwnPart = useSaveOwnPart();

  let fileInputElement = $state<HTMLInputElement>();
  let busyAction = $state<'add' | 'edit' | null>(null);

  let editingPictureId = $state<string>();
  const editingPicture = $derived(editingPictureId ? pictures.find((p) => p.id === editingPictureId) : undefined);
  // A not-yet-uploaded draft picture (in-memory preview) shown in the dialog in "add" mode.
  let draftPicture = $state<IPicture>();
  let draftFile = $state<File>(); // or the replacement for the picture that is being edited
  let editDialogOpen = $state(false);
  const dialogPicture = $derived(draftPicture ?? editingPicture);
  // A new picture isn't kept itself, so its caption comes back only with the same file
  const draftId = $derived(draftPicture ? draftIdOf(draftFile) : (editingPictureId ?? ''));
  function draftIdOf(file: File | undefined): string {
    return [senseId, file?.name, file?.size].join();
  }
  /** New pictures whose creation got no answer, so they may exist already */
  const sentPictures = useDrafts<{draftId: string; picture: IPicture}>('sent-picture');
  // Retain the last picture the dialog showed so it stays mounted for its close animation even after
  // that picture is removed from `pictures` (e.g. deleted from within the dialog). The draft is
  // intentionally NOT cleared on close (only overwritten on the next open) so dialogPicture/isNew
  // stay stable through the fade-out.
  let lastDialogPicture = $state<IPicture>();
  $effect(() => {
    if (dialogPicture) lastDialogPicture = dialogPicture;
  });

  let viewerPictureId = $state<string>();
  let viewerOpen = $state(false);

  // Revokes the current draft's preview blob url (if any). Called whenever a draft is superseded or
  // discarded so previews are freed promptly rather than piling up in the cache until dispose().
  function releaseDraftPreview() {
    if (draftPicture) imageService.releaseLocalPreview(draftPicture.mediaUri);
  }

  function openEditor(picture: IPicture) {
    releaseDraftPreview();
    draftPicture = undefined;
    draftFile = undefined;
    editingPictureId = picture.id;
    editDialogOpen = true;
  }

  // Opens the dialog in "add" mode on an in-memory draft (nothing uploaded/created until Submit).
  function openCreate(file: File) {
    releaseDraftPreview();
    const mediaUri = imageService.registerLocalPreview(file);
    editingPictureId = undefined;
    draftFile = file;
    const sent = sentPictures.newestFirst.find((s) => s.draftId === draftIdOf(file));
    const existing = pictures.find((p) => p.id === sent?.picture.id);
    draftPicture = {id: sent?.picture.id ?? randomId(), mediaUri, caption: $state.snapshot(existing?.caption) ?? {}};
    editDialogOpen = true;
  }

  function openViewer(picture: IPicture) {
    viewerPictureId = picture.id;
    viewerOpen = true;
  }

  async function onFileSelected(event: Event) {
    const target = event.target as HTMLInputElement;
    const file = target.files?.[0];
    // Reset the input so selecting the same file again re-triggers `change`.
    target.value = '';
    if (!file) return;
    busyAction = 'add';
    try {
      openCreate(await convertPicture(file));
    } catch {
      // convertPicture already shows a notification on failure
    } finally {
      busyAction = null;
    }
  }

  /** Undefined when the connection was lost before an answer came */
  async function send<T>(call: () => Promise<T>): Promise<T | undefined> {
    try {
      return await unlessConnectionLost(call);
    } catch (error) {
      if (!(error instanceof ConnectionLostError)) throw error;
      AppNotification.display($t`The change may not have been saved. Try again when the connection is back.`, {type: 'warning', timeout: 'long'});
      return undefined;
    }
  }

  /** False when the connection was lost before an answer came */
  async function save<T>(call: () => Promise<T>, after: (pictures: readonly IPicture[], saved: T) => IPicture[]): Promise<boolean> {
    const answer = await send(async () => ({
      saved: await saveOwnPart(call, (entry, result) => ({
        ...entry,
        senses: entry.senses.map((s) => (s.id === senseId ? {...s, pictures: after((s.pictures ?? []) as IPicture[], result)} : s)),
      })),
    }));
    if (!answer) return false;
    pictures = after(pictures, answer.saved);
    return true;
  }

  async function uploadFile(file: File): Promise<string | null> {
    const response = await send(() => api.saveFile(file, {filename: uniqueUploadFilename(file.name), mimeType: file.type, extraFields: {}}));
    if (!response) return null;
    switch (response.result) {
      case UploadFileResult.SavedLocally:
      case UploadFileResult.SavedToLexbox:
      case UploadFileResult.AlreadyExists:
        // AlreadyExists is not an error here: multiple Picture objects might share one mediaUri
        break;
      case UploadFileResult.TooBig:
        AppNotification.display(tooBigMessage(file), {type: 'error', timeout: 'long'});
        return null;
      case UploadFileResult.NotSupported:
        AppNotification.display($t`Uploading pictures is not supported here`, {type: 'error'});
        return null;
      case UploadFileResult.Error:
        AppNotification.error($t`Unable to upload the picture`, response.errorMessage);
        return null;
    }
    if (!response.mediaUri) throw new Error('saveFile succeeded but returned no mediaUri');
    return response.mediaUri;
  }

  // In-memory replace for a draft: swap the buffered File + preview, no upload yet.
  function replaceDraftFile(file: File): string {
    // The old preview is superseded by this one; free it before registering the replacement.
    releaseDraftPreview();
    const mediaUri = imageService.registerLocalPreview(file);
    draftFile = file;
    if (draftPicture) draftPicture = {...draftPicture, mediaUri};
    return mediaUri;
  }

  async function getPicture(pictureId: string): Promise<IPicture | undefined> {
    return (await api.getEntry(entryId))?.senses.find((s) => s.id === senseId)?.pictures.find((p) => p.id === pictureId);
  }

  async function updatePicture(before: PictureContent, edited: PictureContent, current: IPicture): Promise<IPicture> {
    const {merged, conflicts} = mergePicture(before, edited, current);
    const updated = await api.updatePicture(entryId, senseId, current, merged);
    notifyCaptionNotSaved(conflicts);
    return updated;
  }

  async function createPicture(picture: IPicture): Promise<IPicture> {
    const sent = sentPictures.get(picture.id)?.picture;
    const existing = sent && await getPicture(picture.id);
    if (sent && existing) return updatePicture(sent, picture, existing);
    sentPictures.set(picture.id, {draftId, picture});
    return api.createPicture(entryId, senseId, picture);
  }

  // Upload + create only now. Returns false (dialog stays open) if the upload was rejected.
  async function submitNewPicture({caption}: PictureContent): Promise<boolean> {
    const file = draftFile; // capture before any await; draft state may change later
    const picture = $state.snapshot(draftPicture);
    if (!file || !picture) return false;
    busyAction = 'add';
    try {
      const mediaUri = await uploadFile(file);
      if (!mediaUri) return false; // uploadFile already showed the error notification
      const isSaved = await save(() => createPicture({...picture, caption, mediaUri}), (all, created) => all.some((p) => p.id === created.id)
        ? all.map((p) => (p.id === created.id ? created : p))
        : [...all, created]);
      if (!isSaved) return false;
      sentPictures.delete(picture.id);
      return true;
    } finally {
      busyAction = null;
    }
  }

  // --- Edit dialog operations (act on the picture currently open in the dialog) ---

  // Uploads replacement file and returns its mediaUri, WITHOUT touching the model until dialog is submitted
  async function uploadReplacement(file: File): Promise<string | null> {
    busyAction = 'edit';
    try {
      const mediaUri = await uploadFile(file);
      if (mediaUri) draftFile = file;
      return mediaUri;
    } finally {
      busyAction = null;
    }
  }

  async function submitEdits(before: PictureContent, edited: PictureContent): Promise<boolean> {
    const shown = $state.snapshot(editingPicture);
    if (!shown) {
      AppNotification.display($t`This picture was deleted`, {type: 'error'});
      return false;
    }
    busyAction = 'edit';
    try {
      // What is shown can be older by a moment
      return await save(
        async () => updatePicture(before, edited, await getPicture(shown.id) ?? shown),
        (all, updated) => all.map((p) => (p.id === updated.id ? updated : p)),
      );
    } finally {
      busyAction = null;
    }
  }

  async function deletePicture(pictureId: string): Promise<void> {
    if (!(await dialogsService.promptDelete($t`picture`, undefined, {warning: deletionNote(features)}))) return;
    busyAction = 'edit';
    try {
      // Close the edit dialog (if open on this picture) *before* deleting so its close animation
      // has time to play; harmless when the delete came from the field/menu instead.
      editDialogOpen = false;
      const isDeleted = await save(() => api.deletePicture(entryId, senseId, pictureId), (all) => all.filter((p) => p.id !== pictureId));
      if (isDeleted) sentPictures.delete(pictureId); // choosing its file again is a new picture
    } finally {
      busyAction = null;
    }
  }

  // A picture that was just taken may exist nowhere else, so don't let it go without a word
  async function onDialogRemoved(texts: string[]): Promise<void> {
    const entry = await api.getEntry(entryId);
    if (entry?.senses.some((s) => s.id === senseId)) return;
    notifyMeaningDeleted(viewService.currentView, texts, draftFile);
  }

  function deleteEditingPicture(): Promise<void> {
    return editingPicture ? deletePicture(editingPicture.id) : Promise.resolve();
  }

  async function downloadPicture(picture: IPicture): Promise<void> {
    const result = await downloadPictureFile(api, picture.mediaUri);
    if (!result.success) {
      AppNotification.error($t`Unable to download the picture`, result.errorMessage);
    }
  }

  // The server rejects files above its size limit; the advice differs by format.
  function tooBigMessage(file: File): string {
    return isLosslessImage(file)
      ? $t`This picture is too large to upload. Try reducing the resolution and uploading again.`
      : $t`This picture is too large to upload. Try saving it at a lower JPEG quality and uploading again.`;
  }

  async function takePicture() {
    busyAction = 'add';
    try {
      // Capture errors (e.g. a denied camera permission) propagate to the global error handler
      const result = await platformFeatures.service.captureImage();
      if (result == null) {
        return;
      }
      const extension = pictureExtension(result.contentType, result.fileName);
      const captured = new File([await result.image.arrayBuffer()], generatedPictureFilename(extension), {
        type: result.contentType,
      });
      let file: File;
      try {
        file = await convertPicture(captured);
      } catch {
        return; // convertPicture already shows a notification on failure
      }
      openCreate(file);
    } finally {
      busyAction = null;
    }
  }

  async function convertPicture(file: File): Promise<File> {
    if (isSupportedImageType(file)) {
      return file;
    }
    console.debug('Captured image is not a supported type, converting to JPG...', file);
    try {
      const bitmap = await createImageBitmap(file);
      const canvas = new OffscreenCanvas(bitmap.width, bitmap.height);
      const ctx = canvas.getContext('2d');
      if (!ctx) throw new Error('Unable to get canvas context');
      ctx.drawImage(bitmap, 0, 0);
      bitmap.close();
      const blob = await canvas.convertToBlob({type: 'image/jpeg', quality: 0.9});
      const newFile = new File([blob], file.name.replace(/\.[^.]+$/, '.jpg'), {type: 'image/jpeg'});
      console.debug('Converted captured image to JPG:', newFile);
      return newFile;
    } catch (err) {
      console.error('Error converting captured image to JPG:', err);
      AppNotification.display($t`Unable to convert captured image from ${file.type || file.name || 'unknown'} to a jpeg`, {type: 'error'});
      throw err;
    }
  }
</script>

<div class="flex flex-col gap-2">
  {#if pictures.length > 0}
    <!-- Pictures flow left-to-right and wrap; on a narrow (mobile) screen they stack vertically -->
    <div class="flex flex-wrap gap-4">
      {#each pictures as picture (picture.id)}
        <PictureImage
          {picture}
          {readonly}
          busy={busyAction !== null}
          onView={() => openViewer(picture)}
          onEdit={() => openEditor(picture)}
          onDownload={() => void downloadPicture(picture)}
          onDelete={() => void deletePicture(picture.id)}
        />
      {/each}
    </div>
  {:else if readonly}
    <ReadonlyField placeholder={$t`No pictures`} />
  {/if}

  {#if !readonly}
    <!-- Right-aligned to match the "+ Link a component" button. -->
    <div class="flex flex-wrap justify-end gap-2">
      <Button
        icon="i-mdi-plus"
        size="xs"
        loading={busyAction === 'add'}
        disabled={busyAction !== null}
        onclick={() => fileInputElement?.click()}
      >
        {$t`Add picture`}
      </Button>
      {#if platformFeatures.features.supportsImageCapture}
        <Button
          icon="i-mdi-camera"
          size="xs"
          loading={busyAction === 'add'}
          disabled={busyAction !== null}
          onclick={() => takePicture()}
        >
          {$t`Take photo`}
        </Button>
      {/if}
    </div>
    <!-- Hidden input drives the OS file picker for adding a picture -->
    <input
      bind:this={fileInputElement}
      type="file"
      accept={ACCEPTED_PICTURE_TYPES}
      onchange={onFileSelected}
      class="hidden"
    />
  {/if}
</div>

{#if lastDialogPicture}
  <EditPictureDialog
    bind:open={editDialogOpen}
    picture={dialogPicture ?? lastDialogPicture}
    {draftId}
    isNew={!!draftPicture}
    onUploadReplacement={(file) => (draftPicture ? Promise.resolve(replaceDraftFile(file)) : uploadReplacement(file))}
    onSubmit={(before, edited) => (draftPicture ? submitNewPicture(edited) : submitEdits(before, edited))}
    onDelete={() => (draftPicture ? Promise.resolve() : deleteEditingPicture())}
    onRemoved={(texts) => void onDialogRemoved(texts)}
  />
{/if}

<PictureViewerDialog
  bind:open={viewerOpen}
  bind:pictureId={viewerPictureId}
  {pictures}
  {readonly}
  busy={busyAction !== null}
  onEdit={(picture) => {
    viewerOpen = false;
    openEditor(picture);
  }}
  onDownload={(picture) => void downloadPicture(picture)}
  onDelete={(picture) => void deletePicture(picture.id)}
/>
