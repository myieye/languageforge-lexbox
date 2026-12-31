/* eslint-disable svelte/prefer-svelte-reactivity -- the sets and maps here are bookkeeping, nothing on the screen reads them */
import type {IEntry, IEntryReview, IEntryWithReview} from '$lib/dotnet-types';
import type {IMiniLcmJsInvokable} from '$lib/dotnet-types/generated-types/FwLiteShared/Services/IMiniLcmJsInvokable';
import type {ReadonlyDeep} from 'type-fest';
import {contentOf} from './same-content';

type ReviewApi = Pick<IMiniLcmJsInvokable, 'getEntry' | 'getEntryWithReview' | 'markReviewed'>;

/** The second click of a double click, or one that was meant for what stood here a moment ago, must not mark a word. */
export const LOOK_FIRST_MS = 700;

export interface Loaded {
  entry?: IEntry;
  review?: IEntryReview;
  /** The saves that had ended when it was asked for */
  savesIn: number;
  number: number;
}

/**
 * The open word's review, and the rule for marking it: a mark says that its author saw exactly the changes in `review.seen`,
 * so `review` always belongs to the text on the screen. Both come in one answer and are put on the screen together.
 * - an own edit is seen: after saving, both are loaded again
 * - somebody else's change that arrives while the word is open is seen once it is on the screen, not when the button is pressed
 */
export class OpenWordReview {
  #review = $state.raw<IEntryReview>();
  #changedWhileOpen = $state(false);
  #looked = $state(false);
  #marking = $state(false);
  #lookTimer?: ReturnType<typeof setTimeout>;

  #entryId?: string;
  /** What the user has seen or typed since the word was opened */
  #known = new Set<string>();
  /** The newest version of the word that the user has seen or typed */
  #newest?: ReadonlyDeep<IEntry>;
  /** Own saves of a part that are running, and the versions that came in meanwhile: they may only have that part */
  #savingParts = 0;
  #unexplained = new Set<string>();
  /** The word being marked, and what the user had seen of it when they pressed the button, plus what was still being saved */
  #pressed?: {id: string, known: Set<string>};
  #savesIn = 0;
  #savesStarted = 0;
  #savesEnded = 0;
  #running = new Set<Promise<unknown>>();
  #saveFailed = false;
  #loads = 0;
  #shownLoad = 0;

  /** @param inUse false: nobody has marked a word yet, so opening one doesn't ask for its review */
  constructor(private readonly api: () => ReviewApi, private readonly supported: () => boolean, private readonly inUse: () => boolean) {
  }

  get review(): IEntryReview | undefined {
    return this.#review;
  }

  /** Somebody else's change came up in the open word. True until the word is marked or another one is opened. */
  get changedWhileOpen(): boolean {
    return this.#changedWhileOpen;
  }

  get marking(): boolean {
    return this.#marking;
  }

  /** False for a moment after the word on the screen changed, or the button for it did. */
  get settled(): boolean {
    return this.#looked;
  }

  get canMark(): boolean {
    return this.#looked && !this.#marking && this.supported();
  }

  async load(id: string, withReview = this.inUse()): Promise<Loaded> {
    const [savesIn, number] = [this.#savesEnded, ++this.#loads];
    if (!this.supported() || !withReview) return {entry: await this.api().getEntry(id) ?? undefined, savesIn, number};
    const loaded: IEntryWithReview | undefined = await this.api().getEntryWithReview(id) ?? undefined;
    return {entry: loaded?.entry, review: loaded?.review, savesIn, number};
  }

  /** False for an answer that was overtaken by a newer one. True: put its entry on the screen now. */
  show({entry, review, savesIn, number}: Loaded): boolean {
    if (number < this.#shownLoad) return false;
    this.#shownLoad = number;
    const content = entry && contentOf(entry);
    if (entry?.id !== this.#entryId) {
      this.#entryId = entry?.id;
      this.#known.clear();
      this.#unexplained.clear();
      this.#changedWhileOpen = false;
      this.settle();
    } else if (content && !this.#known.has(content)) {
      if (this.#savingParts) this.#unexplained.add(content);
      else this.#showsChange();
    }
    if (content) this.#known.add(content);
    this.#newest = entry;
    this.#savesIn = savesIn;
    this.#review = review;
    return true;
  }

  /** Every save of the open word goes through here, with the word as it is on the screen. */
  async saving(entry: ReadonlyDeep<IEntry>, save: () => Promise<void>): Promise<void> {
    const content = contentOf(entry);
    if (entry.id === this.#entryId) {
      this.#known.add(content);
      this.#newest = entry;
    }
    if (entry.id === this.#pressed?.id) this.#pressed.known.add(content);
    this.#saveFailed = false;
    try {
      await this.#track(save());
    } catch (error) {
      this.#saveFailed = true;
      throw error;
    }
  }

  async #track(running: Promise<unknown>): Promise<void> {
    this.#savesStarted++;
    this.#running.add(running);
    try {
      await running;
    } finally {
      this.#running.delete(running);
      this.#savesEnded++;
    }
  }

  /**
   * Saves a part of the open word on its own, e.g. a picture. Like every own edit it is seen, and a mark waits for it.
   * @param after the word with what was saved
   */
  async savingPart<T>(save: () => Promise<T>, after: (entry: ReadonlyDeep<IEntry>, saved: T) => ReadonlyDeep<IEntry>): Promise<T> {
    const before = this.#newest;
    this.#savingParts++;
    const running = save();
    // A part that isn't saved is not on the screen either, so it's no reason against a mark
    void this.#track(running).catch(() => undefined);
    try {
      const saved = await running;
      if (before) {
        const withPart = [after(before, saved)];
        // Text can have been saved meanwhile
        if (this.#newest && this.#newest !== before && this.#newest.id === before.id) withPart.push(after(this.#newest, saved));
        for (const expected of withPart.map(contentOf)) {
          if (before.id === this.#entryId) this.#known.add(expected);
          if (before.id === this.#pressed?.id) this.#pressed.known.add(expected);
          this.#unexplained.delete(expected);
        }
        if (before.id === this.#newest?.id) this.#newest = withPart.at(-1);
      }
      return saved;
    } finally {
      if (!--this.#savingParts) {
        if (this.#unexplained.size) this.#showsChange();
        this.#unexplained.clear();
      }
    }
  }

  #showsChange(): void {
    this.#changedWhileOpen = true;
    this.settle();
  }

  /**
   * Marks the word as it is on the screen. False when it can't say that the user saw all of it: when it just changed, or when
   * the user's own edit isn't stored.
   * @param commit saves what is still being typed
   * @param show puts a newer version of the word on the screen
   */
  async mark(commit: () => Promise<void> | undefined, show: (loaded: Loaded) => void): Promise<boolean> {
    const id = this.#entryId;
    if (!this.canMark || !id) return false;
    this.#marking = true;
    const pressed = this.#pressed = {id, known: new Set(this.#known)};
    try {
      let seen = this.#review?.seen;
      const savesIn = this.#savesIn;
      await commit();
      await Promise.allSettled(this.#running);
      if (!seen || savesIn < this.#savesStarted) {
        if (savesIn < this.#savesStarted && this.#saveFailed) return false;
        const loaded = await this.load(id, true);
        if (!loaded.entry || !loaded.review) return false;
        const wasSeen = pressed.known.has(contentOf(loaded.entry));
        if (this.#entryId === id) show(loaded);
        if (!wasSeen) return false;
        seen = loaded.review.seen;
      }
      await this.api().markReviewed([{entryId: id, seen}]);
      if (this.#entryId === id) {
        this.#changedWhileOpen = false;
        this.settle(); // its button undoes the mark now
      }
      return true;
    } finally {
      this.#pressed = undefined;
      this.#marking = false;
    }
  }

  destroy(): void {
    clearTimeout(this.#lookTimer);
  }

  settle(): void {
    this.#looked = false;
    clearTimeout(this.#lookTimer);
    this.#lookTimer = setTimeout(() => this.#looked = true, LOOK_FIRST_MS);
  }
}
