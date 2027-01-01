import {FullDevice} from '$lib/dotnet-types/generated-types/FwLiteShared/LocalSync/Hosting/FullDevice';
import {HostingProblem} from '$lib/dotnet-types/generated-types/FwLiteShared/LocalSync/Hosting/HostingProblem';
import {JoinRejection} from '$lib/dotnet-types/generated-types/FwLiteShared/LocalSync/Hosting/JoinRejection';
import {LocalSyncProblem} from '$lib/dotnet-types/generated-types/FwLiteShared/LocalSync/Hosting/LocalSyncProblem';
import type {IMediaCopyProgress} from '$lib/dotnet-types/generated-types/FwLiteShared/LocalSync/Hosting/IMediaCopyProgress';
import {gPlural, gt} from 'svelte-i18n-lingui';

export function joinRejectionMessage(rejection: JoinRejection | undefined): string {
  switch (rejection) {
    case JoinRejection.Declined:
      return gt`The other device declined.`;
    case JoinRejection.DifferentHistory:
      return gt`The other device has a separate copy of this project that can't be merged with yours.`;
    case JoinRejection.SessionEnded:
      return gt`The other device stopped sharing.`;
    default:
      return gt`The other device didn't let this one join.`;
  }
}

export function localSyncProblemMessage(problem: LocalSyncProblem): string {
  switch (problem) {
    case LocalSyncProblem.HostUnreachable:
      return gt`Can't reach the other device. Check that you're on its Wi-Fi network. Retrying...`;
    case LocalSyncProblem.CouldNotJoin:
      return gt`Couldn't reach the other device. Check that you're on its Wi-Fi network, then try again.`;
    case LocalSyncProblem.DifferentProject:
      return gt`The other device is sharing a different project.`;
    case LocalSyncProblem.DifferentHistory:
      return gt`The other device has a separate copy of this project that can't be merged with yours.`;
    case LocalSyncProblem.NoWritingSystemInCommon:
      return gt`The other device's copy of this project shares no writing system with yours.`;
    case LocalSyncProblem.Failed:
      return gt`Couldn't sync with the other device. Your changes are safe.`;
  }
}

/** Counts the file being copied now, so a single one is "1 of 1". */
export function mediaCopyMessage({sending, done, total}: IMediaCopyProgress): string {
  const current = done + 1;
  return sending
    ? gt`Sending pictures and audio: ${current} of ${total}`
    : gt`Receiving pictures and audio: ${current} of ${total}`;
}

export function mediaFailedMessage(count: number, fullDevice?: FullDevice): string {
  if (fullDevice === FullDevice.ThisDevice) {
    return gPlural(count, {
      one: "There isn't enough space on this device for # more picture or audio file. Make room, then sync again.",
      other: "There isn't enough space on this device for # more pictures and audio files. Make room, then sync again.",
    });
  }
  if (fullDevice === FullDevice.OtherDevice) {
    return gPlural(count, {
      one: "There isn't enough space on the other device for # more picture or audio file. Make room there, then sync again.",
      other: "There isn't enough space on the other device for # more pictures and audio files. Make room there, then sync again.",
    });
  }
  return gPlural(count, {
    one: "# picture or audio file couldn't be copied. FieldWorks Lite tries again each time you sync.",
    other: "# pictures or audio files couldn't be copied. FieldWorks Lite tries again each time you sync.",
  });
}

export function hostingProblemMessage(problem: HostingProblem): string {
  switch (problem) {
    case HostingProblem.WifiOff:
      return gt`Wi-Fi is turned off on this computer. Turn it on, then try again.`;
    case HostingProblem.WifiBusy:
      return gt`Wi-Fi is busy with something else, such as Mobile hotspot. Turn that off, then try again.`;
    case HostingProblem.CantCreateNetwork:
      return gt`This computer couldn't create a Wi-Fi network. Share on a network it's already on instead.`;
    case HostingProblem.CantListen:
      return gt`Couldn't share on that network. Try another one.`;
    case HostingProblem.AlreadyHosting:
      return gt`Another FieldWorks Lite window is already sharing a project. Stop sharing it there first.`;
  }
}
