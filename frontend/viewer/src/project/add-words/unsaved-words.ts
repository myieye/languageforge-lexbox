import {logError} from '$lib/errors/global-errors';
import {forgetWordDrafts, hasWordDrafts} from './word-draft';
import {IndexedDbWordStore, isSaved} from './word-store';

/** `project` is its type and code. Words of every user count, and half-typed ones. */
export async function hasUnsavedWords(project: string): Promise<boolean> {
  if (hasWordDrafts(project)) return true;
  try {
    return (await new IndexedDbWordStore().all(project)).some(word => !word.removed && !isSaved(word));
  } catch (error) {
    logError(error);
    return false;
  }
}

export async function forgetWords(project: string): Promise<void> {
  forgetWordDrafts(project);
  try {
    const store = new IndexedDbWordStore();
    await Promise.all((await store.all(project)).map(({id}) => store.delete(id)));
  } catch (error) {
    logError(error);
  }
}
