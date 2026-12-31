import {watch, type Getter} from 'runed';
import {untrack} from 'svelte';

import {isRichString, same} from '$lib/entry-editor/merge-edit';
import {asString} from '$project/data';

/** What is shown for less than this can't be taken as read */
export const TIME_TO_SEE_IT = 5_000;

export class StompGuard<T> {
  private _dirty = $state(false);
  private _value: T = $state<T>()!;
  /**
   * The last accepted text from the parent and those committed since: getting one of them back is no change from
   * elsewhere, as a save can be answered late or refused, or the change elsewhere was undone.
   */
  #knownTexts: (string | undefined)[];
  #replacedText = $state<string>();
  #replacedSince = 0;
  /** The own text was saved over it, so getting a known text no longer means that the change elsewhere was undone */
  #isSavedOver = false;
  #enteredSince = false;

  constructor(
    private readonly parentGetter: Getter<T>,
    private readonly parentSetter: (value: T) => void,
    /** Lets a parent change that arrives while dirty be kept: returns it with the local changes redone on top. */
    private readonly rebase?: (incoming: T) => T,
  ) {
    this._value = parentGetter();
    this.#knownTexts = [textOf(this._value)];
    watch(parentGetter, (newParentValue) => {
      if (!this._dirty) {
        // accept parent changes
        this._value = newParentValue;
        const text = textOf(newParentValue);
        if (!same(text, this.#knownTexts.at(-1))) this.#replacedText = undefined;
        this.#knownTexts = [text];
      } else if (newParentValue !== this._value) {
        if (this.rebase) this._value = this.rebase(newParentValue);
        else this.#noteReplaced(textOf(newParentValue));
        // revert parent changes, or hand back the rebased value
        parentSetter(this._value);
      }
    });
  }

  get value(): T {
    if (this._dirty) {
      return this._value;
    }
    // we could always return this._value, but this saves us a tick
    return this.parentGetter();
  }

  set value(newValue: T) {
    if (!untrack(() => this._dirty)) this.#forgetReplaced(textOf(newValue));
    this._dirty = true;
    this._value = newValue;
    this.parentSetter(this._value);
  }

  get isDirty(): boolean {
    return this._dirty;
  }

  /** A text from elsewhere that the local changes replace. Stays after they are committed, until a change after the user came back to the field. */
  get replacedText(): string | undefined {
    return this.#replacedText;
  }

  /**
   * For a text that the save of `own` found. Returns since when it has been shown, or undefined if this isn't where `own`
   * was typed, e.g. the same field in a dialog.
   */
  showReplaced(own: string, text: string): number | undefined {
    const current = textOf(this.value);
    if (!this._dirty && !same(current, own)) return undefined;
    this.#setReplaced(same(current, text) ? undefined : text);
    this.#isSavedOver = true;
    return this.#replacedSince;
  }

  /** The user comes to the field, and so sees what is shown below it */
  enter(): void {
    this.#enteredSince = true;
  }

  commitAndUnlock(): void {
    this.assertMatchesParent();
    this._dirty = false;
    this.#knownTexts.push(textOf(this._value));
    this.#isSavedOver = true;
  }

  #noteReplaced(incoming: string | undefined): void {
    const isKnown = [textOf(this._value), ...this.#knownTexts].some((text) => same(text, incoming));
    if (!isKnown) this.#setReplaced(incoming ?? '');
    else if (!this.#isSavedOver) this.#setReplaced(undefined);
  }

  /** Typing can go on without a look at the note, e.g. after Enter, or when the window was hidden as it appeared */
  #forgetReplaced(typed: string | undefined): void {
    const isRead = this.#enteredSince && Date.now() - this.#replacedSince >= TIME_TO_SEE_IT;
    if (
      isRead ||
      same(
        typed,
        untrack(() => this.#replacedText),
      )
    )
      this.#replacedText = undefined;
  }

  #setReplaced(text: string | undefined): void {
    if (text === this.#replacedText) return;
    this.#replacedText = text;
    this.#replacedSince = Date.now();
    this.#isSavedOver = false;
    this.#enteredSince = false;
  }

  private assertMatchesParent(): void {
    const parentValue = this.parentGetter();
    if (parentValue !== this._value) {
      const p = $state.snapshot(parentValue);
      const v = $state.snapshot(this._value);
      if (import.meta.env.DEV) {
        throw new Error(
          `Expected parent value to match the guard value. (${JSON.stringify(p)}) (${JSON.stringify(v)})`,
        );
      } else {
        console.error('Expected parent value to match the guard value', p, v);
        this.parentSetter(this._value); // revert to guard value
      }
    }
  }
}

function textOf(value: unknown): string | undefined {
  return typeof value === 'string' || isRichString(value) ? asString(value) : undefined;
}
