import {watch, type Getter} from 'runed';
import type {ReadonlyDeep} from 'type-fest';

import type {IEntry} from '$lib/dotnet-types';
import {ConnectionLostError, onConnectionRestored, unlessConnectionLost} from '$lib/services/backend-connection';
import {useMiniLcmApi} from '$lib/services/service-provider';
import {useProjectContext} from '$project/project-context.svelte';
import {copy} from './entry-persistence.svelte';
import {changedTexts, mergeEdit} from './merge-edit';

type Edit = {before: ReadonlyDeep<IEntry>; after: IEntry};
type Options = {
  onSettled: (entryId: string) => void;
  onNotSaved: (entry: IEntry, typedTexts: string[]) => void;
};

// Outlive the entry view, so an edit still being saved can be shown again when its entry is reopened.
/* eslint-disable svelte/prefer-svelte-reactivity -- never read for rendering, and written while Svelte removes fields */
const unsaved = new Map<string, Edit>();
const sending = new Set<string>();
/* eslint-enable svelte/prefer-svelte-reactivity */

/** Saves an entry after each edit. An edit is kept only while the backend hasn't answered; a refused one is given up. */
export class EntryAutosave {
  readonly #api = useMiniLcmApi();
  readonly #keyPrefix: string;
  /** The entry as last read or saved: an edit is what differs from it. */
  #base: ReadonlyDeep<IEntry> | undefined;
  /** The last edits wait for the connection to come back. */
  disconnected = $state(false);

  constructor(savedEntry: Getter<ReadonlyDeep<IEntry> | undefined>, private readonly options: Options) {
    const {projectType, projectCode} = useProjectContext();
    // The type too: a FieldWorks project and its copy share their code and ids.
    this.#keyPrefix = `unsaved-entry:${projectType}:${projectCode}:`;
    watch(savedEntry, (entry) => {
      this.#base = entry;
    });
    onConnectionRestored(() => {
      for (const [key, {after}] of unsaved) {
        if (key.startsWith(this.#keyPrefix)) void this.#api.getEntry(after.id).then((e) => this.resume(after.id, e));
      }
    });
  }

  hasUnsaved(entryId: string): boolean {
    return unsaved.has(this.#key(entryId));
  }

  save(entry: IEntry): void {
    if (this.#base?.id !== entry.id) throw new Error('Not sure what to compare against');
    const key = this.#key(entry.id);
    this.#keep(key, {before: unsaved.get(key)?.before ?? this.#base, after: $state.snapshot(entry)});
    void this.#send(key);
  }

  /** Saves what is left of an edit that a lost connection or a reload interrupted. Returns the entry including it. */
  resume(entryId: string, current: IEntry | undefined): IEntry | undefined {
    const key = this.#key(entryId);
    const edit = unsaved.get(key) ?? tryStorage((storage) => JSON.parse(storage.getItem(key) ?? 'null') as Edit | null);
    if (!edit) return current;
    const {merged, conflicts} = mergeEdit<ReadonlyDeep<IEntry> | undefined>(edit.before, edit.after, current);
    const entry = merged as IEntry | undefined;
    if (sending.has(key)) return entry;
    if (conflicts.length) this.options.onNotSaved(edit.after, conflicts.flatMap((c) => c.texts));
    if (current && entry && entry !== current) {
      this.#keep(key, {before: copy(current), after: copy(entry)});
      void this.#send(key);
    } else {
      this.#forget(key);
      this.disconnected = false;
      this.options.onSettled(entryId);
    }
    return entry;
  }

  async #send(key: string): Promise<void> {
    await Promise.resolve(); // fields removed together also save together
    if (sending.has(key)) return;
    sending.add(key);
    try {
      let edit: Edit | undefined;
      while ((edit = unsaved.get(key))) {
        const {before, after} = edit;
        try {
          await unlessConnectionLost(() => this.#api.updateEntry(before as IEntry, after));
          // Not the version the backend returns: that can hold changes from elsewhere that aren't on screen yet
          if (this.#base === before) this.#base = after;
        } catch (error) {
          if (error instanceof ConnectionLostError) {
            this.disconnected = true;
            return;
          }
          this.options.onNotSaved(after, changedTexts(before, after));
          setTimeout(() => { throw error; }); // for the global error handler
        }
        const newest = unsaved.get(key)!.after;
        if (newest === after) this.#forget(key);
        else this.#keep(key, {before: after, after: newest});
      }
    } finally {
      sending.delete(key);
    }
    this.disconnected = false;
    this.options.onSettled(key.slice(this.#keyPrefix.length));
  }

  #key(entryId: string): string {
    return this.#keyPrefix + entryId;
  }

  // A page that lost its backend reloads by itself. Session storage survives that, but not closing the tab, so an
  // edit can't turn up weeks later or for the next user of the computer.
  #keep(key: string, edit: Edit): void {
    unsaved.set(key, edit);
    tryStorage((storage) => storage.setItem(key, JSON.stringify(edit)));
  }

  #forget(key: string): void {
    unsaved.delete(key);
    tryStorage((storage) => storage.removeItem(key));
  }
}

function tryStorage<T>(action: (storage: Storage) => T): T | undefined {
  try {
    return action(sessionStorage);
  } catch (error) {
    console.warn('Session storage is full or blocked', error);
  }
}
