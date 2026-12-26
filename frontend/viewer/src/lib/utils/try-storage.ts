export function tryStorage<R>(action: (storage: Storage) => R): R | undefined {
  try {
    return action(sessionStorage);
  } catch (error) {
    console.warn('Session storage is full or blocked', error);
  }
}

/** For a deleted project: what was typed there must not turn up when it is downloaded again. */
export function forgetProject(type: 'crdt' | 'fwdata', code: string): void {
  tryStorage((storage) => Object.keys(storage)
    .filter((key) => /^(draft|unsaved)-/.test(key) && key.split(':', 3).slice(1).join(':') === `${type}:${code}`)
    .forEach((key) => storage.removeItem(key)));
}
