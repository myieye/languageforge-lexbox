let focused: HTMLElement | undefined;

/**
 * Puts the focus on something that can't be typed in, so that Tab goes on from there. For when the app moves the focus
 * at a moment that the user didn't choose: somebody who is still typing would change a text field without noticing.
 */
export function focusArea(area: HTMLElement | null | undefined, label: string): void {
  const active = document.activeElement;
  // The user went somewhere else meanwhile. A dialog that has the focus is the one that is closing.
  if (!area || active && active !== document.body && active !== focused && !active.closest('[role="dialog"]')) return;
  // Only while it has the focus: a click beside a field shouldn't focus it
  const attributes = {tabindex: '-1', role: 'group', 'aria-label': label};
  Object.entries(attributes).forEach(([name, value]) => area.setAttribute(name, value));
  area.addEventListener('blur', () => Object.keys(attributes).forEach(name => area.removeAttribute(name)), {once: true});
  area.focus({preventScroll: true});
  focused = area;
}
