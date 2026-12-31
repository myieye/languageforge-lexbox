import {DotnetService} from '$lib/dotnet-types';
import {FwLitePlatform} from '$lib/dotnet-types/generated-types/FwLiteShared/FwLitePlatform';

export function tryStorage<R>(action: (storage: Storage) => R, getStorage = () => sessionStorage): R | undefined {
  try {
    return action(getStorage());
  } catch (error) {
    console.warn('Browser storage is full or blocked', error);
  }
}

/** For text that nobody handed in. A phone closes apps in the background, and session storage goes with them. */
export function tryDraftStorage<R>(action: (storage: Storage) => R): R | undefined {
  return tryStorage(action, () => isPhoneApp() ? localStorage : sessionStorage);
}

function isPhoneApp(): boolean {
  const os = window.lexbox?.ServiceProvider.tryGetService(DotnetService.FwLiteConfig)?.os;
  return os === FwLitePlatform.Android || os === FwLitePlatform.iOS;
}

function draftKeys(storage: Storage, project: string): string[] {
  const keys = Array.from({length: storage.length}, (_, i) => storage.key(i)!);
  return keys.filter((key) => /^(draft|unsaved)-/.test(key) && key.split(':', 3).slice(1).join(':') === project);
}

/** `project` is its type and code, as in the keys. A picture that was sent is no text, and an empty list is what remains of others. */
export function hasDrafts(project: string): boolean {
  const has = (storage: Storage) => draftKeys(storage, project)
    .some((key) => !key.startsWith('draft-sent-picture:') && storage.getItem(key) !== '[]');
  // Unsaved edits are always in session storage
  return !!tryStorage(has) || !!tryDraftStorage(has);
}

export function forgetDrafts(project: string): void {
  const forget = (storage: Storage) => draftKeys(storage, project).forEach((key) => storage.removeItem(key));
  tryStorage(forget);
  tryDraftStorage(forget);
}
