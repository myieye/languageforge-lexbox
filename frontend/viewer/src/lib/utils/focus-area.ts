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
  // A space that belongs to what is still being typed shouldn't scroll the area away
  const onKeydown = (event: KeyboardEvent) => { if (event.key === ' ' && event.target === area) event.preventDefault(); };
  area.addEventListener('keydown', onKeydown);
  area.addEventListener('blur', function onBlur() {
    if (document.activeElement === area) return; // only the window lost the focus
    Object.keys(attributes).forEach(name => area.removeAttribute(name));
    area.removeEventListener('keydown', onKeydown);
    area.removeEventListener('blur', onBlur);
  });
  area.focus({preventScroll: true});
  focused = area;
}
