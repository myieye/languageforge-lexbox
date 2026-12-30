import type {IPicture} from '$lib/dotnet-types';
import type {IMiniLcmJsInvokable} from '$lib/dotnet-types/generated-types/FwLiteShared/Services/IMiniLcmJsInvokable';
import {AppNotification} from '$lib/notifications/notifications';
import {saveFile} from '$lib/utils/save-file';
import {gt} from 'svelte-i18n-lingui';
import {mergeEdit} from '../merge-edit';

type PictureContent = Pick<IPicture, 'caption' | 'mediaUri'>;

/** What changed elsewhere since `before` stays, unless it was changed in `edited` too. */
export function mergePicture(before: PictureContent, edited: PictureContent, current: IPicture): IPicture {
  function contentOf({caption, mediaUri}: PictureContent) {
    return {caption: caption ?? {}, mediaUri};
  }
  return {...current, ...mergeEdit(contentOf(before), contentOf(current), contentOf(edited)).merged};
}

export type DownloadPictureResult = {success: true} | {success: false; errorMessage?: string};

export async function downloadPictureFile(api: IMiniLcmJsInvokable, mediaUri: string): Promise<DownloadPictureResult> {
  const file = await api.getFileStream(mediaUri, true);
  if (!file.stream) return {success: false, errorMessage: file.errorMessage ?? undefined};
  const blob = await new Response(await file.stream.stream()).blob();
  await saveFile(blob, file.fileName ?? 'picture');
  return {success: true};
}

export function notifyMeaningDeleted(typedTexts: string[]): void {
  const text = typedTexts.join('\n');
  AppNotification.error(gt`The picture was not saved, because its meaning was deleted`, text, text || undefined);
}
