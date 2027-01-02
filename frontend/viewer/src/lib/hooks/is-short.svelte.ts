import {createSubscriber} from 'svelte/reactivity';
import {on} from 'svelte/events';

const SHORT = 500;

/**
 * Whether little room is left, i.e. above the keyboard of a phone. Not a media query: in most phone browsers
 * the keyboard only makes the visual viewport smaller. Put it on an element as `data-short`, for the variant `short:`.
 */
export class IsShort {
  static #subscribe = createSubscriber((update) => {
    if (window.visualViewport) return on(window.visualViewport, 'resize', update);
  });

  static get value(): boolean {
    this.#subscribe();
    const viewport = window.visualViewport;
    // zooming in makes it smaller too
    return !!viewport && viewport.height * viewport.scale <= SHORT;
  }
}
