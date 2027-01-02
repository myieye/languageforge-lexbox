import type {IPicture} from '$lib/dotnet-types';
import type {IMiniLcmJsInvokable} from '$lib/dotnet-types/generated-types/FwLiteShared/Services/IMiniLcmJsInvokable';
import {AppNotification} from '$lib/notifications/notifications';
import {saveFile} from '$lib/utils/save-file';
import {pt} from '$lib/views/view-text';
import type {View} from '$lib/views/view-data';
import {gt} from 'svelte-i18n-lingui';
import {mergeEdit, type Conflict} from '../merge-edit';

export type PictureContent = Pick<IPicture, 'caption' | 'mediaUri'>;

/** What changed elsewhere since `before` stays, and `notifyCaptionNotSaved` offers the own text to copy. Only a replaced file wins. */
export function mergePicture(before: PictureContent, edited: PictureContent, current: IPicture): {merged: IPicture, conflicts: Conflict[]} {
  const {merged: caption, conflicts} = mergeEdit(before.caption ?? {}, edited.caption ?? {}, current.caption ?? {});
  const mediaUri = edited.mediaUri === before.mediaUri ? current.mediaUri : edited.mediaUri;
  return {merged: {...current, caption, mediaUri}, conflicts};
}

export function notifyCaptionNotSaved(conflicts: Conflict[]): void {
  if (!conflicts.length) return;
  const text = conflicts.flatMap((c) => c.texts).join('\n');
  AppNotification.error(gt`Some of your last changes to "${gt`Caption`}" were not saved`, text, text);
}

export type DownloadPictureResult = {success: true} | {success: false; errorMessage?: string};

export async function downloadPictureFile(api: IMiniLcmJsInvokable, mediaUri: string): Promise<DownloadPictureResult> {
  const file = await api.getFileStream(mediaUri, true);
  if (!file.stream) return {success: false, errorMessage: file.errorMessage ?? undefined};
  const blob = await new Response(await file.stream.stream()).blob();
  await saveFile(blob, file.fileName ?? 'picture');
  return {success: true};
}

/** @param file is only on this device and would be gone with the message */
export function notifyMeaningDeleted(view: View, typedTexts: string[], file?: File): void {
  const message = pt(gt`The picture was not saved, because its sense was deleted or moved`, gt`The picture was not saved, because its meaning was deleted or moved`, view);
  const text = typedTexts.join('\n') || undefined;
  if (!file) return void AppNotification.error(message, text, text);
  AppNotification.displayAction(message, {label: gt`Download picture`, callback: () => void saveFile(file, file.name)}, {type: 'warning', description: text});
}
