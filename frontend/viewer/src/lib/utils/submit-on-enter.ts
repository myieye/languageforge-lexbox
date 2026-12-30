import {IsMobile} from '$lib/hooks/is-mobile.svelte';

/** A key that belongs to an IME/Keyman composition, such as Enter to confirm it; older Safari reports it as keyCode 229 without isComposing */
export function isComposing(event: KeyboardEvent): boolean {
  return event.isComposing || event.keyCode === 229;
}

/**
 * Whether a keydown in a form dialog should submit it: a plain Enter typed into a text field, on desktop.
 * Enter on a button or picker keeps its own action (e.g. Cancel), Shift+Enter is a line break in rich text,
 * and on mobile Enter moves to the next field.
 */
export function isSubmitEnter(event: KeyboardEvent): boolean {
  if (event.key !== 'Enter' || event.shiftKey || IsMobile.value) return false;
  if (isComposing(event)) return false;
  const target = event.target;
  return target instanceof HTMLInputElement || (target instanceof HTMLElement && target.isContentEditable);
}
