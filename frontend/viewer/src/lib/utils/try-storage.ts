export function tryStorage<R>(action: (storage: Storage) => R): R | undefined {
  try {
    return action(sessionStorage);
  } catch (error) {
    console.warn('Session storage is full or blocked', error);
  }
}

/** `project` is its type and code, as in the keys. */
export function isDraftOf(key: string, project: string): boolean {
  return /^(draft|unsaved)-/.test(key) && key.split(':', 3).slice(1).join(':') === project;
}

function draftKeys(storage: Storage, project: string): string[] {
  return Object.keys(storage).filter((key) => isDraftOf(key, project));
}

/** A picture that was sent is no text, and an empty list is what remains of others. */
export function hasDrafts(project: string): boolean {
  return !!tryStorage((storage) => draftKeys(storage, project)
    .some((key) => !key.startsWith('draft-sent-picture:') && storage.getItem(key) !== '[]'));
}

export function forgetDrafts(project: string): void {
  tryStorage((storage) => draftKeys(storage, project).forEach((key) => storage.removeItem(key)));
}
