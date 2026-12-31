import type {IMiniLcmJsInvokable} from '$lib/dotnet-types';
import {ReadFileResult} from '$lib/dotnet-types/generated-types/MiniLcm/Media/ReadFileResult';
import type {IReadFileResponseJs} from '$lib/dotnet-types/generated-types/FwLiteShared/Services/IReadFileResponseJs';
import {guessMimeType} from '$lib/media-manager/media-file-utils';
import {AppNotification} from '$lib/notifications/notifications';
import {gt} from 'svelte-i18n-lingui';

/** Says why there is nothing to play */
export function notifyNoRecording(file: IReadFileResponseJs): void {
  switch (file.result) {
    case ReadFileResult.NotFound:
      AppNotification.display(gt`File not found`, {type: 'warning', timeout: 'long'});
      break;
    case ReadFileResult.NotUploaded:
      AppNotification.display(gt`This file hasn't arrived yet. The device it was added on still has to send it.`, {
        type: 'warning',
        timeout: 'long',
      });
      break;
    case ReadFileResult.Offline:
      AppNotification.display(gt`Offline, unable to download`, {type: 'warning', timeout: 'long'});
      break;
    case ReadFileResult.NotLoggedIn:
      AppNotification.display(gt`Not logged in, unable to download`, {type: 'warning', timeout: 'long'});
      break;
    default:
      AppNotification.error(gt`Unknown error ${file.errorMessage ?? file.result}`);
      break;
  }
}

/** Downloads it if it isn't on this device yet. Undefined, with a notice, if that isn't possible. */
export async function loadRecording(api: IMiniLcmJsInvokable, mediaUri: string): Promise<Blob | undefined> {
  const file = await api.getFileStream(mediaUri, true);
  if (!file.stream) {
    notifyNoRecording(file);
    return undefined;
  }
  // Response(stream).blob() drops Content-Type, and WebKit refuses to play an untyped blob (NotSupportedError)
  const headers = file.fileName ? {'Content-Type': guessMimeType(file.fileName)} : undefined;
  return await new Response(await file.stream.stream(), {headers}).blob();
}

export function isNotFoundAudioId(audioId: string): boolean {
  return audioId === 'sil-media://not-found/00000000-0000-0000-0000-000000000000';
}
