import {useEventListener} from 'runed';
import {onDestroy} from 'svelte';

import {ConnectionLostError, isConnectionLost, onConnectionRestored, unlessConnectionLost} from '$lib/services/backend-connection';
import {delay} from '$lib/utils/time';
import {tryStorage} from '$lib/utils/try-storage';
import {logError} from '$lib/errors/global-errors';
import {changedTexts, mergeEdit, mergeEdits, same, type Conflict, type Edit} from './merge-edit';

/**
 * - waiting: not sent, because the connection is lost or an earlier edit is unanswered.
 * - sent: the backend will answer.
 * - refused: somebody else changed the same text; what is left of it is about to be redone.
 * - unanswered: may or may not be saved, because the connection was lost or the page reloaded before the answer.
 */
type UnsavedEdit<T> = Edit<T> & {status: 'waiting' | 'sent' | 'refused' | 'unanswered'; onlyIfUnchanged?: boolean; user?: string};

/** What of an edited object is gone, if that is why the edit isn't saved. */
export type Removed = 'all' | 'part' | {mergedInto: string};

/** To notice a message and what it says */
const READING_TIME_MS = 3000;
/** The message about a text that isn't saved can't wait long for the reason: until it comes, nothing says that the text is lost. */
const REASON_WAIT_MS = 1000;

type Options<T> = {
  /** Unique for the project and the type of object. */
  storageKey: () => string;
  /** Can be known later than this is created. Edits from before anybody was signed in are redone for whoever opens the project next. */
  user?: () => string | undefined;
  load: (id: string) => Promise<T | undefined>;
  /** For an object that can't be loaded: what the one is called that it was merged into, if it was. */
  mergedInto?: (id: string) => Promise<string | undefined>;
  /** Resolves to what is saved then. Undefined if nothing was, because `onlyIfUnchanged` and somebody else changed the same text. */
  save: (before: T, after: T, onlyIfUnchanged: boolean) => Promise<T | undefined>;
  /** Returns what takes the message back, for when the text is saved after all. */
  onNotSaved: (edited: T, typedTexts: string[], removed?: Removed) => (() => void) | void;
};

/** An edit that was given up. `after` is what it became with the edits that were made on top of it. */
type RefusedEdit<T> = Edit<T> & {texts: string[]; takeBack?: () => void};

/**
 * Sends each edit at once, because a closing page can't send anything later; the backend saves them in that order.
 * An edit is kept only while the backend hasn't answered; a refused one is given up. After a lost connection or a reload,
 * what is left of the kept edits is redone. Create one per project, so that edits outlive the view they were made in.
 */
export class Autosave<T extends {id: string}> {
  // eslint-disable-next-line svelte/prefer-svelte-reactivity -- never read for rendering, and written while Svelte removes fields
  readonly #unsaved = new Map<string, UnsavedEdit<T>[]>();
  // eslint-disable-next-line svelte/prefer-svelte-reactivity
  readonly #settledCallbacks = new Set<(id: string) => void>();
  // eslint-disable-next-line svelte/prefer-svelte-reactivity
  readonly #refusedCallbacks = new Set<(edit: Edit<T>) => void>();
  // eslint-disable-next-line svelte/prefer-svelte-reactivity
  readonly #givenUpCallbacks = new Set<(edited: T, stored: T | undefined) => void>();
  // eslint-disable-next-line svelte/prefer-svelte-reactivity
  readonly #refused = new Map<string, RefusedEdit<T>[]>();
  /** Of other users of this tab, from before a reload. They wait until those are back. */
  // eslint-disable-next-line svelte/prefer-svelte-reactivity
  readonly #ofOthers = new Map<string, UnsavedEdit<T>[]>();
  /** Refused so shortly ago that a page that closes now took the message with it before anybody could read it. */
  #justRefused: UnsavedEdit<T>[] = [];
  /** What a closing page leaves to the next one, beside what is unsaved. */
  // eslint-disable-next-line svelte/prefer-svelte-reactivity
  readonly #left = new Map<string, (Edit<T> & Pick<UnsavedEdit<T>, 'user'>)[]>();
  #isClosing = false;
  /** Some edits wait for the connection to come back. */
  interrupted = $state(false);

  constructor(private readonly options: Options<T>) {
    onConnectionRestored(() => this.#recoverAll());
    // Captured, because fields and views still save when they hear of it
    useEventListener(() => window, 'pagehide', () => {
      this.#isClosing = true;
      for (const edit of this.#justRefused) this.leaveToNextPage(edit);
    }, {capture: true});
    useEventListener(() => window, 'pageshow', () => this.#onShown());
  }

  /** Call once, when the backend can be called: redoes what was unsaved when the page reloaded. */
  start(): void {
    const user = this.options.user?.();
    for (const [id, stored] of this.#stored()) {
      const edits = stored.filter((edit) => !user || !edit.user || edit.user === user);
      if (edits.length < stored.length) this.#ofOthers.set(id, stored.filter((edit) => !edits.includes(edit)));
      this.#keep(id, edits.map((edit) => ({...edit, status: edit.status === 'waiting' ? 'waiting' : 'unanswered'})));
    }
    this.#recoverAll();
  }

  hasUnsaved(id: string): boolean {
    return this.#unsaved.has(id);
  }

  /** Calls back when an object has no unsaved edits anymore. */
  onSettled(callback: (id: string) => void): void {
    this.#settledCallbacks.add(callback);
    onDestroy(() => this.#settledCallbacks.delete(callback));
  }

  /** Calls back when the backend refused an edit, before the object is settled. */
  onRefused(callback: (edit: Edit<T>) => void): void {
    this.#refusedCallbacks.add(callback);
    onDestroy(() => this.#refusedCallbacks.delete(callback));
  }

  /** Calls back when an edit or a part of it is given up, with what is there instead. */
  onGivenUp(callback: (edited: T, stored: T | undefined) => void): void {
    this.#givenUpCallbacks.add(callback);
    onDestroy(() => this.#givenUpCallbacks.delete(callback));
  }

  #giveUp(edited: T, stored: T | undefined): void {
    this.#givenUpCallbacks.forEach((callback) => callback(edited, stored));
  }

  /**
   * An edit replaces what somebody else wrote since `before`, and `save` says what that was, unless `onlyIfUnchanged`. Then theirs stays, and the own text
   * is shown to copy, as after a lost connection. So `before` has to be what the edit began with, however old that is.
   */
  save(before: T, after: T, {onlyIfUnchanged = false} = {}): void {
    if (same(before, after)) return; // a field that is removed can report its change twice
    const {id} = after;
    this.#refused.get(id)?.forEach((refused) => (refused.after = mergeEdit(before, after, refused.after).merged));
    const edits = this.#unsaved.get(id) ?? [];
    if (!isConnectionLost() && !isInterrupted(edits)) {
      const edit: UnsavedEdit<T> = {before, after, status: 'sent', onlyIfUnchanged};
      this.#keep(id, [...edits, edit]);
      void this.#send(edit);
      return;
    }
    const last = edits.at(-1);
    const user = this.options.user?.();
    if (last?.status === 'waiting' && (last.user ?? user) === user && same(last.after, before)) this.#keep(id, [...edits.slice(0, -1), {...last, after}]);
    else this.#keep(id, [...edits, {before, after, status: 'waiting'}]);
    void this.#recover(id);
  }

  /** For a closing page: the next one in this tab saves the edit, or shows its text if that isn't possible. */
  leaveToNextPage(edit: Edit<T> & Pick<UnsavedEdit<T>, 'user'>): void {
    const {id} = edit.after;
    this.#left.set(id, [...(this.#left.get(id) ?? []), {...edit, user: edit.user ?? this.options.user?.()}]);
    this.#store(id);
  }

  /** The browser can bring a page back as it was. */
  #onShown(): void {
    if (!this.#isClosing) return;
    this.#isClosing = false;
    const ids = [...this.#left.keys()];
    this.#left.clear();
    ids.forEach((id) => this.#store(id));
    this.#recoverAll();
  }

  /** What `current` is with the unsaved edits. */
  withUnsaved(id: string, current: T | undefined): T | undefined {
    const edits = this.#unsaved.get(id);
    return edits ? mergeEdits<T | undefined>(edits, current).merged : current;
  }

  #recoverAll(): void {
    for (const id of [...this.#unsaved.keys()]) void this.#recover(id);
  }

  async #recover(id: string, refused?: UnsavedEdit<T>): Promise<void> {
    let current: T | undefined;
    let mergedInto: string | null | undefined;
    try {
      current = await unlessConnectionLost(() => this.options.load(id));
      if (!current) mergedInto = await this.#mergedInto(id);
    } catch (error) {
      const isLost = error instanceof ConnectionLostError;
      const [first] = this.#unsaved.get(id) ?? [];
      if (first?.status === 'refused' && (isLost || !refused)) {
        first.status = 'unanswered';
        this.#keep(id, this.#unsaved.get(id)!);
      }
      if (isLost) return;
      throw error; // for a refused edit, #send gives it up
    }
    const edits = this.#unsaved.get(id);
    if (!edits || !isInterrupted(edits)) return;
    if (refused && same(refused.before, current)) throw new Error('A save was refused, though nobody changed what it began with'); // or it would be tried for ever
    const {merged, conflicts} = mergeEdits<T | undefined>(edits, current);
    if (conflicts.length) {
      this.#giveUp(edits.at(-1)!.after, merged);
      this.options.onNotSaved(edits.at(-1)!.after, conflicts.flatMap((c) => c.texts), whatIsRemoved(current, conflicts, mergedInto));
      this.#keepWhileRead(edits);
    }
    if (!current || !merged || same(current, merged)) {
      this.#settle(id, []);
      return;
    }
    const edit: UnsavedEdit<T> = {before: current, after: merged, status: 'sent', onlyIfUnchanged: true};
    this.#keep(id, [edit]);
    void this.#send(edit);
  }

  async #send(edit: UnsavedEdit<T>): Promise<void> {
    const {before, after} = edit;
    const {id} = after;
    try {
      const saved = await unlessConnectionLost(() => this.options.save(before, after, !!edit.onlyIfUnchanged));
      if (!saved) {
        if (!this.#unsaved.get(id)?.includes(edit)) return; // redone already, with an edit before it
        edit.status = 'refused';
        this.#keep(id, this.#unsaved.get(id)!);
        await this.#recover(id, edit);
        return;
      }
      // The backend accepts an edit to a part that was deleted, and drops it.
      const dropped = mergeEdit(before, after, saved).conflicts.flatMap((c) => (c.deleted ? c.texts : []));
      if (dropped.length) {
        this.#giveUp(after, saved);
        this.options.onNotSaved(after, dropped, 'part');
        this.#keepWhileRead([edit]);
      }
      this.#takeBack(id, saved);
    } catch (error) {
      // The connection of a closing page is gone, so its calls fail at once
      if (error instanceof ConnectionLostError || this.#isClosing) {
        edit.status = 'unanswered';
        this.#keep(id, this.#unsaved.get(id) ?? []);
        return;
      }
      const refused = this.#refuse(edit);
      this.#refusedCallbacks.forEach((callback) => callback({before, after}));
      this.#giveUp(after, before);
      logError(error); // not shown, as it would cover the message with the text
      const removed = await this.#whatIsRemoved(edit);
      if (this.#isClosing) { // the next page says it
        edit.status = 'unanswered';
        this.#keep(id, this.#unsaved.get(id) ?? []);
        return;
      }
      // The next edit can be saved by now
      if (this.#refused.get(id)?.includes(refused)) {
        refused.takeBack = this.options.onNotSaved(after, refused.texts, removed) ?? undefined;
        this.#keepWhileRead([edit]);
      }
    }
    this.#settle(id, (this.#unsaved.get(id) ?? []).filter((e) => e !== edit));
  }

  #keepWhileRead(edits: UnsavedEdit<T>[]): void {
    if (this.#isClosing) edits.forEach((edit) => this.leaveToNextPage(edit));
    this.#justRefused.push(...edits);
    setTimeout(() => (this.#justRefused = this.#justRefused.filter((e) => !edits.includes(e))), READING_TIME_MS);
  }

  async #whatIsRemoved({before, after}: Edit<T>): Promise<Removed | undefined> {
    try {
      const current = await unlessConnectionLost(() => this.options.load(after.id));
      const mergedInto = current ? undefined : await this.#mergedInto(after.id);
      return whatIsRemoved(current, current ? mergeEdit(before, after, current).conflicts : [], mergedInto);
    } catch {
      return undefined;
    }
  }

  /** Null if nobody knows it in time. */
  async #mergedInto(id: string): Promise<string | null | undefined> {
    try {
      return await unlessConnectionLost(() => Promise.race([this.options.mergedInto?.(id), delay(REASON_WAIT_MS).then(() => null)]));
    } catch (error) {
      if (error instanceof ConnectionLostError) throw error;
      logError(error); // the text is shown anyway
      return undefined;
    }
  }

  #refuse(edit: UnsavedEdit<T>): RefusedEdit<T> {
    const {before, after} = edit;
    const edits = this.#unsaved.get(after.id) ?? [];
    const later = edits.slice(edits.indexOf(edit) + 1);
    const refused: RefusedEdit<T> = {
      before,
      after: later.reduce((result, next) => mergeEdit(next.before, next.after, result).merged, after),
      texts: changedTexts(before, after),
    };
    this.#refused.set(after.id, [...(this.#refused.get(after.id) ?? []), refused]);
    return refused;
  }

  /** Takes back the messages about refused edits of which nothing is missing now, e.g. as a longer text was saved. */
  #takeBack(id: string, saved: T): void {
    const edits = this.#refused.get(id);
    if (!edits) return;
    const missing = edits.filter(({before, after}) => {
      const {merged, conflicts} = mergeEdit(before, after, saved);
      return conflicts.length > 0 || !same(merged, saved);
    });
    if (missing.length) this.#refused.set(id, missing);
    else this.#refused.delete(id);
    this.#justRefused = this.#justRefused.filter((e) => !edits.some((edit) => edit.before === e.before && !missing.includes(edit)));
    for (const edit of edits) {
      // The same text in two fields can share a message
      if (!missing.includes(edit) && !missing.some(({texts}) => same(texts, edit.texts))) edit.takeBack?.();
    }
  }

  #settle(id: string, left: UnsavedEdit<T>[]): void {
    this.#keep(id, left);
    if (!left.length) this.#settledCallbacks.forEach((callback) => callback(id));
    else if (left[0].status === 'refused') void this.#recover(id); // it had to wait for the edits before it
  }

  // A page that lost its backend reloads by itself. Session storage survives that, but not closing the tab, so an
  // edit can't turn up weeks later or for the next user of the computer.
  #keep(id: string, edits: UnsavedEdit<T>[]): void {
    if (edits.length) this.#unsaved.set(id, edits);
    else this.#unsaved.delete(id);
    this.interrupted = [...this.#unsaved.values()].some((unsaved) => isInterrupted(unsaved) && unsaved[0].status !== 'refused');
    const user = this.options.user?.();
    for (const edit of edits) edit.user ??= user;
    this.#store(id);
  }

  #store(id: string): void {
    const unsaved = this.#unsaved.get(id) ?? [];
    const left = (this.#left.get(id) ?? []).filter((edit) => !unsaved.some((e) => same(e.before, edit.before) && same(e.after, edit.after)));
    const stored: UnsavedEdit<T>[] = [...this.#ofOthers.get(id) ?? [], ...left.map((edit) => ({...edit, status: 'waiting' as const})), ...unsaved];
    const key = this.#storagePrefix + id;
    tryStorage((storage) => (stored.length ? storage.setItem(key, JSON.stringify(stored)) : storage.removeItem(key)));
  }

  #stored(): [string, UnsavedEdit<T>[]][] {
    return tryStorage((storage) => Object.keys(storage)
      .filter((key) => key.startsWith(this.#storagePrefix))
      .map((key) => [key.slice(this.#storagePrefix.length), JSON.parse(storage.getItem(key)!) as UnsavedEdit<T>[]])) ?? [];
  }

  get #storagePrefix(): string {
    return `unsaved-${this.options.storageKey()}:`;
  }
}

/** Edits after an interrupted one can't be sent, because it isn't known what they are based on. */
function isInterrupted<T>(edits: UnsavedEdit<T>[]): boolean {
  return edits.length > 0 && edits[0].status !== 'sent';
}

function whatIsRemoved(current: unknown, conflicts: Conflict[], mergedInto?: string | null): Removed | undefined {
  if (!current && mergedInto === null) return undefined;
  if (!current) return typeof mergedInto !== 'string' ? 'all' : {mergedInto};
  const typed = conflicts.filter((c) => c.texts.length);
  return typed.length && typed.every((c) => c.deleted) ? 'part' : undefined;
}
