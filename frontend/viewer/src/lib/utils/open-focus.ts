import {onMount, tick} from 'svelte';

import {findFirstTabbable} from './tabbable';

type OpenAutoFocus = (event: Event) => void;

/**
 * For the `onOpenAutoFocus` of e.g. a dialog. bits-ui focuses the first field in the next frame, also if the user is
 * already typing in another one by then. This leaves the focus alone once it is inside.
 */
export function focusUnlessInside(content: () => HTMLElement | null, onOpenAutoFocus?: OpenAutoFocus): OpenAutoFocus {
  return (event) => {
    onOpenAutoFocus?.(event);
    if (event.defaultPrevented) return;
    event.preventDefault();
    requestAnimationFrame(() => {
      const element = content();
      if (!element || element.dataset.state === 'closed' || element.contains(document.activeElement)) return;
      (findFirstTabbable(element) ?? element).focus();
    });
  };
}

/**
 * Instead of the `autofocus` attribute, which Svelte sets too: Safari focuses such a field in the next frame, also if
 * the user is already typing in another one by then.
 */
export function focusOnMount(element: () => HTMLElement | null, autofocus: () => boolean | null | undefined): void {
  onMount(() => {
    if (autofocus()) void tick().then(() => document.activeElement === document.body && element()?.focus());
  });
}
