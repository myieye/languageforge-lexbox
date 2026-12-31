<script lang="ts">
  import {t} from 'svelte-i18n-lingui';
  import {Button} from '$lib/components/ui/button';
  import * as Dialog from '$lib/components/ui/dialog';
  import {useBackHandler} from '$lib/utils/back-handler.svelte';
  import {watch} from 'runed';
  import AudioProvider from './audio-provider.svelte';
  import AudioEditor from './audio-editor.svelte';
  import {useMiniLcmApi} from '$lib/services/service-provider';
  import {UploadFileResult} from '$lib/dotnet-types/generated-types/MiniLcm/Media/UploadFileResult';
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
  useBackHandler({addToStack: () => open, onBack: () => (open = false), key: 'audio-dialog'});
  const api = useMiniLcmApi();

  let submitting = $state(false);
  let finalAudio = $state<File>();
  const tooBig = $derived((finalAudio?.size ?? 0) > 10 * 1024 * 1024);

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
    } finally {
      if (isCurrent()) submitting = false;
    }
  }

  async function uploadAudio() {
    if (!finalAudio) throw new Error($t`No file to upload`);
    const response = await api.saveFile(finalAudio, {
      filename: finalAudio.name,
      mimeType: finalAudio.type,
      extraFields: {},
    });
    switch (response.result) {
      case UploadFileResult.SavedLocally:
      case UploadFileResult.AlreadyExists: // this exact audio is already saved, so reuse it
        AppNotification.display($t`Audio saved locally`, {type: 'success', timeout: 'short'});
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
    selectedFile = file;
  }

  function onRecordingComplete(blob: Blob) {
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
</script>

<Dialog.Root bind:open>
  <Dialog.DialogContent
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
      <AudioProvider {onFileSelected} {onRecordingComplete} />
    {:else}
      <AudioEditor audio={selectedFile} bind:finalAudio onDiscard={clearAudio} />
      {#if tooBig}
        <p class="text-destructive text-lg text-end">{$t`File too big`}</p>
      {/if}
      <Dialog.DialogFooter>
        <Button onclick={() => (open = false)} variant="secondary">{$t`Cancel`}</Button>
        <Button onclick={() => submitAudio()} disabled={tooBig || !finalAudio || !canSave} loading={submitting}>
          {$t`Save audio`}
        </Button>
      </Dialog.DialogFooter>
    {/if}
  </Dialog.DialogContent>
</Dialog.Root>
