import {watch, type Getter} from 'runed';
import {untrack} from 'svelte';

import {isRichString, same} from '$lib/entry-editor/merge-edit';
import {asString} from '$project/data';

export class StompGuard<T> {
  private _dirty = $state(false);
  private _value: T = $state<T>()!;
  /** The text without the local changes. */
  #baseText: string | undefined;
  #replacedText = $state<string>();

  constructor(
    private readonly parentGetter: Getter<T>,
    private readonly parentSetter: (value: T) => void,
    /** Lets a parent change that arrives while dirty be kept: returns it with the local changes redone on top. */
    private readonly rebase?: (incoming: T) => T,
  ) {
    this._value = parentGetter();
    this.#baseText = textOf(this._value);
    watch(parentGetter, (newParentValue) => {
      if (!this._dirty) {
        // accept parent changes
        this._value = newParentValue;
        if (this.#rebaseText(newParentValue)) this.#replacedText = undefined;
      } else if (newParentValue !== this._value) {
        if (this.rebase) this._value = this.rebase(newParentValue);
        else if (!same(textOf(newParentValue), textOf(this._value)) && this.#rebaseText(newParentValue)) {
          this.#replacedText = this.#baseText ?? '';
        }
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
    if (!untrack(() => this._dirty)) this.#replacedText = undefined;
    this._dirty = true;
    this._value = newValue;
    this.parentSetter(this._value);
  }

  get isDirty(): boolean {
    return this._dirty;
  }

  /** A text from elsewhere that the local changes replace. Stays after they are committed, until the next change. */
  get replacedText(): string | undefined {
    return this.#replacedText;
  }

  commitAndUnlock(): void {
    this.assertMatchesParent();
    this._dirty = false;
    this.#rebaseText(this._value);
  }

  /** Returns whether the text is another one than before. */
  #rebaseText(value: T): boolean {
    const before = this.#baseText;
    this.#baseText = textOf(value);
    return !same(before, this.#baseText);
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
