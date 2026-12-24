export function tryStorage<R>(action: (storage: Storage) => R): R | undefined {
  try {
    return action(sessionStorage);
  } catch (error) {
    console.warn('Session storage is full or blocked', error);
  }
}
