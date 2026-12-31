import {Context} from 'runed';

import type {ReplacedText} from '$lib/entry-editor/replaced-texts';

type Field = {
  isFor: (replaced: ReplacedText) => boolean;
  /** Returns since when it has been shown, or undefined if it can't be */
  show: (replaced: ReplacedText) => number | undefined;
  isShown: (replaced: ReplacedText) => boolean;
};
type Tell = (texts: ReplacedText[]) => void;

/** Whoever leaves a field by opening another word would hardly see what is shown below it */
const TIME_TO_SEE_IT = 5_000;

/** The text fields on the screen, so that each can show what a save replaced in it */
export class ReplacedTextFields {
  readonly #fields = new Set<Field>();
  readonly #shown = new Map<Field, {replaced: ReplacedText; since: number; tell: Tell}>();

  add(field: Field): () => void {
    this.#fields.add(field);
    return () => {
      this.#fields.delete(field);
      const shown = this.#shown.get(field);
      this.#shown.delete(field);
      if (shown && field.isShown(shown.replaced) && Date.now() - shown.since < TIME_TO_SEE_IT)
        shown.tell([shown.replaced]);
    };
  }

  /** `tell` gets the texts that no field shows, or not for long enough */
  show(texts: ReplacedText[], tell: Tell): void {
    tell(
      texts.filter((replaced) => {
        let isShown = false;
        for (const field of this.#fields) {
          const since = field.isFor(replaced) ? field.show(replaced) : undefined;
          if (since === undefined) continue;
          this.#shown.set(field, {replaced, since, tell});
          isShown = true;
        }
        return !isShown;
      }),
    );
  }
}

export const replacedTextFields = new Context<ReplacedTextFields>('replaced-text-fields');
