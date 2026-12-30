import {onDestroy} from 'svelte';

const sources = new Set<() => boolean>();

/** Lets others ask before they leave the page, for text that isn't saved while typing. Call it while a component is set up. */
export function reportUnsavedText(hasText: () => boolean): void {
  sources.add(hasText);
  onDestroy(() => sources.delete(hasText));
}

/** Any other open dialog counts too: it closes with the page, whatever is typed in it. */
export function hasUnsavedText(ownDialog?: HTMLElement | null): boolean {
  return [...sources].some(hasText => hasText())
    || [...document.querySelectorAll('[role=dialog][data-state=open]')].some(dialog => dialog !== ownDialog);
}
