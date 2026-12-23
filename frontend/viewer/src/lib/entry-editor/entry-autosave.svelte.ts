import {watch, type Getter} from 'runed';
import {onDestroy} from 'svelte';
import type {ReadonlyDeep} from 'type-fest';

import type {IEntry} from '$lib/dotnet-types';
import {ConnectionLostError, onConnectionRestored, unlessConnectionLost} from '$lib/services/backend-connection';
import {useMiniLcmApi} from '$lib/services/service-provider';
import {useProjectContext} from '$project/project-context.svelte';
import {copy} from './entry-persistence.svelte';
import {changedTexts, mergeEdits, same, type Edit} from './merge-edit';

type EntryEdit = Edit<ReadonlyDeep<IEntry>>;
type Options = {
  onSettled: (entryId: string) => void;
  onNotSaved: (entry: ReadonlyDeep<IEntry>, typedTexts: string[]) => void;
};

/* eslint-disable svelte/prefer-svelte-reactivity -- never read for rendering, and written while Svelte removes fields */
/** The edits the backend hasn't answered, oldest first. They outlive the entry view, to show them when it is reopened. */
const unsaved = new Map<string, EntryEdit[]>();
/** The unsaved edits that can still be answered. The others were interrupted by a lost connection. */
const inFlight = new Set<EntryEdit>();
const instances = new Set<EntryAutosave>();
/* eslint-enable svelte/prefer-svelte-reactivity */

/**
 * Sends each edit at once, because a closing page can't send anything later; the backend saves them in that order.
 * An edit is kept only while the backend hasn't answered; a refused one is given up.
 */
export class EntryAutosave {
  readonly #api = useMiniLcmApi();
  readonly #keyPrefix: string;
  /** What the screen shows apart from the next edit: an edit is what differs from it. */
  #base: ReadonlyDeep<IEntry> | undefined;
  #notSentYet: EntryEdit | undefined;
  /** The last edits wait for the connection to come back. */
  disconnected = $state(false);

  constructor(shownEntry: Getter<ReadonlyDeep<IEntry> | undefined>, private readonly options: Options) {
    const {projectType, projectCode} = useProjectContext();
    // The type too: a FieldWorks project and its copy share their code and ids.
    this.#keyPrefix = `unsaved-entry:${projectType}:${projectCode}:`;
    watch(shownEntry, (entry) => {
      this.#base = entry;
    });
    onConnectionRestored(() => {
      for (const key of unsaved.keys()) {
        if (key.startsWith(this.#keyPrefix)) void this.#recover(key);
      }
    });
    instances.add(this);
    onDestroy(() => instances.delete(this));
  }

  hasUnsaved(entryId: string): boolean {
    return unsaved.has(this.#key(entryId));
  }

  save(entry: IEntry): void {
    if (this.#base?.id !== entry.id) throw new Error('Not sure what to compare against');
    const key = this.#key(entry.id);
    const edits = unsaved.get(key) ?? [];
    const interrupted = isInterrupted(edits);
    const after = $state.snapshot(entry);
    if (this.#notSentYet && this.#notSentYet === edits.at(-1)) {
      // Fields removed together also save together, and so does everything typed without a connection
      this.#notSentYet.after = after;
      this.#keep(key, edits);
    } else {
      const edit = {before: this.#base, after};
      this.#keep(key, [...edits, edit]);
      this.#notSentYet = edit;
      if (!interrupted) void this.#send(key, edit);
    }
    if (interrupted) void this.#recover(key);
    this.#base = after;
  }

  /** Saves what is left of edits that a lost connection or a reload interrupted. Returns the entry including them. */
  resume(entryId: string, current: IEntry | undefined): IEntry | undefined {
    const key = this.#key(entryId);
    const edits = unsaved.get(key) ?? tryStorage((storage) => JSON.parse(storage.getItem(key) ?? 'null') as EntryEdit[] | null);
    if (!edits?.length) return current;
    const {merged, conflicts} = mergeEdits<ReadonlyDeep<IEntry> | undefined>(edits, current);
    const entry = merged as IEntry | undefined;
    if (!isInterrupted(edits)) return entry;
    if (conflicts.length) this.options.onNotSaved(edits.at(-1)!.after, conflicts.flatMap((c) => c.texts));
    if (current && entry && !same(current, entry)) {
      const edit = {before: copy(current), after: copy(entry)};
      this.#keep(key, [edit]);
      void this.#send(key, edit);
    } else {
      this.#settle(key, []);
    }
    return entry;
  }

  async #recover(key: string): Promise<void> {
    const entryId = key.slice(this.#keyPrefix.length);
    try {
      const current = await unlessConnectionLost(() => this.#api.getEntry(entryId));
      if (isInterrupted(unsaved.get(key))) this.resume(entryId, current);
    } catch (error) {
      if (!(error instanceof ConnectionLostError)) throw error;
    }
    EntryAutosave.#updateDisconnected();
  }

  async #send(key: string, edit: EntryEdit): Promise<void> {
    inFlight.add(edit);
    await Promise.resolve();
    if (this.#notSentYet === edit) this.#notSentYet = undefined;
    const {before, after} = edit;
    try {
      await unlessConnectionLost(() => this.#api.updateEntry(before as IEntry, after as IEntry));
    } catch (error) {
      if (error instanceof ConnectionLostError) {
        inFlight.delete(edit);
        EntryAutosave.#updateDisconnected();
        return;
      }
      this.options.onNotSaved(after, changedTexts(before, after));
      setTimeout(() => { throw error; }); // for the global error handler
    }
    inFlight.delete(edit);
    this.#settle(key, unsaved.get(key)?.filter((e) => e !== edit) ?? []);
  }

  #settle(key: string, left: EntryEdit[]): void {
    this.#keep(key, left);
    EntryAutosave.#updateDisconnected();
    if (left.length) return;
    // Not only this one: the entry view may have been closed and opened again meanwhile
    for (const instance of instances) {
      if (key.startsWith(instance.#keyPrefix)) instance.options.onSettled(key.slice(instance.#keyPrefix.length));
    }
  }

  static #updateDisconnected(): void {
    for (const instance of instances) {
      instance.disconnected = [...unsaved].some(([key, edits]) => key.startsWith(instance.#keyPrefix) && isInterrupted(edits));
    }
  }

  // A page that lost its backend reloads by itself. Session storage survives that, but not closing the tab, so an
  // edit can't turn up weeks later or for the next user of the computer.
  #keep(key: string, edits: EntryEdit[]): void {
    if (edits.length) unsaved.set(key, edits);
    else unsaved.delete(key);
    tryStorage((storage) => (edits.length ? storage.setItem(key, JSON.stringify(edits)) : storage.removeItem(key)));
  }

  #key(entryId: string): string {
    return this.#keyPrefix + entryId;
  }
}

function isInterrupted(edits: EntryEdit[] | undefined): boolean {
  return !!edits?.length && !inFlight.has(edits[0]);
}

function tryStorage<T>(action: (storage: Storage) => T): T | undefined {
  try {
    return action(sessionStorage);
  } catch (error) {
    console.warn('Session storage is full or blocked', error);
  }
}
