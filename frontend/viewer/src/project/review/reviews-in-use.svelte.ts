import type {IMiniLcmJsInvokable} from '$lib/dotnet-types';
import {useProjectContext} from '$project/project-context.svelte';

const symbol = Symbol.for('fw-lite-reviews-in-use');

/** Whether this project reviews words. Until somebody marks one, nothing but a menu item offers it. */
export function useReviewsInUse(): ReviewsInUse {
  return useProjectContext().getOrAdd(symbol, () => new ReviewsInUse());
}

export class ReviewsInUse {
  #current = $state(false);

  /** Stays true until the project is closed, so that undoing the first mark doesn't take the controls away under the user. */
  get current(): boolean {
    return this.#current;
  }

  marked(): void {
    this.#current = true;
  }

  async check(api: Pick<IMiniLcmJsInvokable, 'hasReviewMarks'>): Promise<void> {
    if (!this.#current && await api.hasReviewMarks()) this.#current = true;
  }
}
