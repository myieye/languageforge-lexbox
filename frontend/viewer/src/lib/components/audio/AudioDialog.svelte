<script lang="ts">
  import {t} from 'svelte-i18n-lingui';
  import {Button} from '$lib/components/ui/button';
  import * as AlertDialog from '$lib/components/ui/alert-dialog';
  import * as Dialog from '$lib/components/ui/dialog';
  import {useBackHandler} from '$lib/utils/back-handler.svelte';
  import {watch} from 'runed';
  import AudioProvider from './audio-provider.svelte';
  import AudioEditor from './audio-editor.svelte';
  import {useMiniLcmApi} from '$lib/services/service-provider';
  import {UploadFileResult} from '$lib/dotnet-types/generated-types/MiniLcm/Media/UploadFileResult';
  import {ConnectionLostError, unlessConnectionLost} from '$lib/services/backend-connection';
  import {AppNotification} from '$lib/notifications/notifications';
  import {tick, type Snippet} from 'svelte';
  import {cn} from '$lib/utils';
  import {generatedMediaFilename} from '$lib/utils/media-filename';

  let {
    open = $bindable(false),
    selectedFile = $bindable(),
    title = undefined,
    fieldId = undefined,
    wsId = undefined,
    onSubmit = () => {},
    canSave = true,
    getFocusTarget = undefined,
    children = undefined,
  }: {
    open: boolean;
    /** Set as long as there is audio that isn't saved */
    selectedFile?: File;
    title?: string;
    fieldId?: string;
    wsId?: string;
    onSubmit?: (audioId: string) => void;
    /** False once the field is read-only or gone. The dialog stays, so the audio can still be downloaded */
    canSave?: boolean;
    /** Gets the focus when the dialog closes. Without it nothing does, because the record button takes it too early */
    getFocusTarget?: () => HTMLElement | null;
    children?: Snippet;
  } = $props();
  const api = useMiniLcmApi();

  let submitting = $state(false);
  let recording = $state(false);
  let finalAudio = $state<File>();
  let isFile = $state(false);
  const tooBig = $derived((finalAudio?.size ?? 0) > 10 * 1024 * 1024);

  let confirmingDiscard = $state(false);
  let ignoredBacks = $state(0);
  // Back takes this dialog off the back stack, so it has to go on again if the user stays
  useBackHandler({
    addToStack: () => ignoredBacks >= 0 && open && !confirmingDiscard,
    onBack: () => {
      if (submitting) ignoredBacks++;
      else leave();
    },
    key: 'audio-dialog',
  });
  useBackHandler({
    addToStack: () => confirmingDiscard,
    onBack: () => (confirmingDiscard = false),
    key: 'discard-audio-dialog',
  });

  /** Leaving without pressing a button can be a slip, and a recording can't be typed again */
  function leave() {
    if (submitting) return; // saving can't be stopped, and if it fails the audio must still be here
    if (selectedFile || recording) confirmingDiscard = true;
    else open = false;
  }

  function setOpen(value: boolean) {
    if (value) open = true;
    else leave();
  }

  watch(
    () => open,
    () => {
      if (!open) reset();
    },
  );

  watch(
    () => selectedFile,
    () => {
      if (!selectedFile) finalAudio = undefined;
    },
  );

  function close() {
    open = false;
    reset();
  }

  function reset() {
    clearAudio();
  }

  function clearAudio() {
    selectedFile = undefined;
    submitting = false;
    recording = false;
    confirmingDiscard = false;
  }

  async function submitAudio() {
    const file = selectedFile;
    if (!file) throw new Error('No audio to upload');
    // Someone can cancel during the upload, and even open the dialog again for another field
    const isCurrent = () => selectedFile === file;

    submitting = true;
    try {
      const audioId = await uploadAudio();
      if (!isCurrent() || !canSave) return;
      onSubmit(audioId);
      close();
    } catch (error) {
      if (!(error instanceof ConnectionLostError)) throw error;
      if (isCurrent())
        AppNotification.display($t`The audio may not have been saved. Try again when the connection is back.`, {
          type: 'warning',
          timeout: 'long',
        });
    } finally {
      if (isCurrent()) submitting = false;
    }
  }

  async function uploadAudio() {
    if (!finalAudio) throw new Error($t`No file to upload`);
    const file = finalAudio;
    // Otherwise it would wait for the answer forever
    const response = await unlessConnectionLost(() =>
      api.saveFile(file, {
        filename: file.name,
        mimeType: file.type,
        extraFields: {},
      }),
    );
    switch (response.result) {
      case UploadFileResult.SavedLocally:
      case UploadFileResult.AlreadyExists: // this exact audio is already saved, so reuse it
        AppNotification.display($t`Audio saved on this device`, {type: 'success', timeout: 'short'});
        break;
      case UploadFileResult.SavedToLexbox:
        AppNotification.display($t`Audio saved and uploaded to Lexbox`, {type: 'success', timeout: 'short'});
        break;
      case UploadFileResult.TooBig:
        throw new Error($t`File too big`);
      case UploadFileResult.NotSupported:
        throw new Error($t`File saving not supported`);
      case UploadFileResult.Error:
        throw new Error(response.errorMessage ?? $t`Unknown error`);
    }
    if (!response.mediaUri) throw new Error('No mediaUri returned');

    return response.mediaUri;
  }

  function onFileSelected(file: File) {
    isFile = true;
    selectedFile = file;
  }

  function onRecordingComplete(blob: Blob) {
    isFile = false;
    const fileExt = mimeTypeToFileExtension(blob.type);
    // Not every field body sets a fieldId (picture captions don't), and a name starting with a bare
    // ws code reads like the ws were the field.
    const name = generatedMediaFilename({field: fieldId ?? 'audio', ws: wsId}, fileExt);
    selectedFile = new File([blob], name, {type: blob.type});
  }

  function mimeTypeToFileExtension(mimeType: string) {
    if (mimeType.startsWith('audio/')) {
      const baseType = mimeType.split(';')[0];
      switch (baseType) {
        case 'audio/mpeg':
        case 'audio/mp3':
          return 'mp3';
        case 'audio/wav':
        case 'audio/wave':
        case 'audio/x-wav':
          return 'wav';
        case 'audio/ogg':
          return 'ogg';
        case 'audio/webm':
          return 'webm';
        case 'audio/aac':
          return 'aac';
        case 'audio/m4a':
          return 'm4a';
        default:
          return 'audio';
      }
    }
    return 'bin';
  }

  async function returnFocus() {
    await tick(); // the field swaps its button when it gets audio
    getFocusTarget?.()?.focus();
  }

  function onDiscard() {
    selectedFile = undefined;
  }
</script>

<Dialog.Root bind:open={() => open, setOpen}>
  <Dialog.DialogContent
    hideClose={submitting}
    onOpenAutoFocus={(e) => e.preventDefault()}
    onCloseAutoFocus={returnFocus}
    class={cn('sm:min-h-[min(calc(100%-16px),30rem)]', children ? 'grid-rows-[auto_auto_1fr]' : 'grid-rows-[auto_1fr]')}
  >
    <Dialog.DialogHeader>
      <Dialog.DialogTitle>{title || $t`Add audio`}</Dialog.DialogTitle>
      {#if !canSave}
        <p class="text-destructive" role="alert">
          {$t`This can't be changed any more, so the audio can't be saved here. Download it to keep it.`}
        </p>
      {/if}
    </Dialog.DialogHeader>
    {#if children}
      <!-- Ensure children only occupy 1 grid row -->
      <div>{@render children?.()}</div>
    {/if}
    {#if !selectedFile}
      <AudioProvider {onFileSelected} {onRecordingComplete} bind:recording />
    {:else}
      <AudioEditor audio={selectedFile} bind:finalAudio {onDiscard} {isFile} saving={submitting} />
      {#if tooBig}
        <p class="text-destructive text-lg text-end">{$t`File too big`}</p>
      {/if}
      <Dialog.DialogFooter>
        <Button onclick={() => (open = false)} disabled={submitting} variant="secondary">{$t`Cancel`}</Button>
        <Button onclick={() => submitAudio()} disabled={tooBig || !finalAudio || !canSave} loading={submitting}>
          {$t`Save audio`}
        </Button>
      </Dialog.DialogFooter>
    {/if}
  </Dialog.DialogContent>
</Dialog.Root>

<AlertDialog.Root bind:open={confirmingDiscard}>
  <AlertDialog.Content>
    <AlertDialog.Header>
      <AlertDialog.Title>{$t`Discard this audio?`}</AlertDialog.Title>
    </AlertDialog.Header>
    <AlertDialog.Description>{$t`It hasn't been saved yet.`}</AlertDialog.Description>
    <AlertDialog.Footer>
      <Button onclick={() => (confirmingDiscard = false)} variant="secondary">{$t`Don't discard`}</Button>
      <Button onclick={() => (open = false)} variant="destructive">{$t`Discard`}</Button>
    </AlertDialog.Footer>
  </AlertDialog.Content>
</AlertDialog.Root>
