import type {IEntry} from '$lib/dotnet-types';
import type {ReadonlyDeep} from 'type-fest';
import {getContext, setContext} from 'svelte';

const key = Symbol('own-part-saves');

/**
 * Runs a save that doesn't go through the save of the whole entry, e.g. of a picture.
 * @param after the entry with what was saved
 */
export type SaveOwnPart = <T>(save: () => Promise<T>, after: (entry: ReadonlyDeep<IEntry>, saved: T) => ReadonlyDeep<IEntry>) => Promise<T>;

/** Lets the open entry tell the user's own change from somebody else's. */
export function initSaveOwnPart(save: SaveOwnPart): void {
  setContext(key, save);
}

export function useSaveOwnPart(): SaveOwnPart {
  return getContext<SaveOwnPart | undefined>(key) ?? (save => save());
}
