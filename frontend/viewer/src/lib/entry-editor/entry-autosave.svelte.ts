import {watch, type Getter} from 'runed';
import type {ReadonlyDeep} from 'type-fest';

import type {IEntry} from '$lib/dotnet-types';
import {ConnectionLostError, onConnectionRestored, unlessConnectionLost} from '$lib/services/backend-connection';
import {useSaveHandler} from '$lib/services/save-event-service.svelte';
import {useMiniLcmApi} from '$lib/services/service-provider';
import {useProjectContext} from '$project/project-context.svelte';
import {changedTexts, missingTexts} from './changed-texts';
import {type Props} from './object-editors/EntryEditor.svelte';

type Draft = {before: ReadonlyDeep<IEntry>; after: IEntry; refused: boolean};

/** Saves the open entry after each edit, and keeps an edit that could not be saved until it is. */
export class EntryAutosave {
  readonly #api = useMiniLcmApi();
  readonly #saveHandler = useSaveHandler();
  readonly #projectCode = useProjectContext().projectCode;

  /** The last version known to be saved: a save sends what differs from it. */
  #base: ReadonlyDeep<IEntry> | undefined;
  /** Replaces the base once the running saves, which were typed into the old one, are done. */
  #nextBase: ReadonlyDeep<IEntry> | undefined;
  /** What the editor last asked to save, until it is saved. */
  #latest: IEntry | undefined;
  /** What the editor held when the backend last refused a save. */
  #refused: IEntry | undefined;
  #queue: Promise<void> = Promise.resolve();
  // Not reactive: saves can start while Svelte is removing a field, when other code still reads the old state
  #running = 0;
  #failure = $state<'disconnected' | 'refused'>();

  /** `onSaved` runs when nothing is waiting to be saved any more. */
  constructor(savedEntry: Getter<ReadonlyDeep<IEntry> | undefined>, private readonly onSaved: () => void) {
    watch(savedEntry, (entry) => {
      if (entry && entry.id === this.#base?.id && this.#running) {
        this.#nextBase = entry;
        return;
      }
      if (entry?.id !== this.#base?.id) {
        this.#failure = this.#latest = this.#refused = this.#nextBase = undefined;
      }
      this.#base = entry;
    });
    onConnectionRestored(() => {
      if (this.#failure === 'disconnected') void this.retry();
    });
  }

  get failure() {
    return this.#failure;
  }

  /** The editor holds edits that the project doesn't have (yet), so a refreshed entry must not replace them. */
  get hasUnsavedEdits(): boolean {
    return this.#running > 0 || !!this.#failure;
  }

  get entryEditorProps(): Pick<Props, 'onchange' | 'ondelete'> {
    return {
      onchange: (changed: {entry: IEntry}) => void this.save(changed.entry),
      ondelete: (deleted: {entry: IEntry}) => void this.save(deleted.entry),
    };
  }

  async save(entry: IEntry): Promise<void> {
    if (this.#base?.id !== entry.id) throw new Error('Not sure what to compare against');
    this.#latest = $state.snapshot(entry);
    this.#keepDraft();
    await this.retry();
  }

  async retry(): Promise<void> {
    this.#running++;
    const attempt = this.#queue.then(() => this.#send()).finally(() => {
      this.#running--;
      if (!this.hasUnsavedEdits) this.onSaved();
    });
    this.#queue = attempt.catch(() => {});
    await attempt;
  }

  /** Resolves once every save so far has succeeded or failed. */
  settled(): Promise<void> {
    return this.#queue;
  }

  async #send(): Promise<void> {
    const after = this.#latest;
    if (!after) return;
    try {
      await this.#sendDifference(after);
    } catch (error) {
      if (error instanceof ConnectionLostError) {
        this.#failure = 'disconnected';
        return;
      }
      this.#failure = 'refused';
      this.#refused = after;
      this.#keepDraft();
      throw error;
    }
  }

  async #sendDifference(after: IEntry): Promise<void> {
    try {
      await this.#update(this.#base!, after);
    } catch (error) {
      const refused = this.#refused;
      if (error instanceof ConnectionLostError || !refused || refused === after) throw error;
      // The refused change is part of every later difference, so save what came after it on its own.
      await this.#update(refused, after);
      this.#failure = 'refused';
      this.#refused = after;
      return;
    }
    // Not the version the backend returns: that can hold changes from elsewhere that the editor doesn't show yet,
    // and the next save would undo them.
    this.#base = after;
    this.#failure = this.#refused = undefined;
    if (this.#latest !== after) {
      this.#keepDraft();
      return;
    }
    sessionStorage.removeItem(this.#draftKey(after.id));
    this.#base = this.#nextBase ?? after;
    this.#latest = this.#nextBase = undefined;
  }

  #update(before: ReadonlyDeep<IEntry>, after: IEntry): Promise<IEntry> {
    return this.#saveHandler.handleSave(() =>
      unlessConnectionLost(() => this.#api.updateEntry(before as IEntry, after)));
  }

  // A page that lost its backend reloads by itself. Session storage survives that, but not closing the tab, so a
  // draft can't turn up weeks later or for the next user of the computer.
  #draftKey(entryId: string): string {
    return `unsaved-entry:${this.#projectCode}:${entryId}`;
  }

  #keepDraft(): void {
    const draft: Draft = {before: this.#base!, after: this.#latest!, refused: this.#failure === 'refused'};
    try {
      sessionStorage.setItem(this.#draftKey(draft.after.id), JSON.stringify(draft));
    } catch (error) {
      console.warn('Could not keep a draft of the entry', error);
    }
  }

  /**
   * The edits that a reload or leaving the entry interrupted: `entry` to put back in the editor and save. If the entry
   * has changed since, that could undo the change, so then only the `notSaved` texts.
   */
  takeDraft(current: IEntry): {entry?: IEntry; notSaved?: string[]} {
    const key = this.#draftKey(current.id);
    const json = sessionStorage.getItem(key);
    if (!json) return {};
    sessionStorage.removeItem(key);
    const {before, after, refused} = JSON.parse(json) as Draft;
    if (JSON.stringify(current) === JSON.stringify(before)) return {entry: after};
    const notSaved = missingTexts(current, changedTexts(before, after));
    // A refused change can be without text, e.g. a new order
    return notSaved.length || refused ? {notSaved} : {};
  }
}
