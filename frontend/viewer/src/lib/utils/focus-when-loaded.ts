/**
 * Focuses an element that may still be loading, such as a list row that first renders as a skeleton.
 * Gives up after two seconds, or once the user puts focus somewhere else.
 */
export function focusWhenLoaded(find: () => HTMLElement | null | undefined): void {
  const deadline = performance.now() + 2000;
  const focusedBefore = document.activeElement;
  function tryFocus() {
    const focused = document.activeElement;
    if (focused && focused !== document.body && focused !== focusedBefore) return;
    const elem = find();
    elem?.focus({preventScroll: true});
    // A list row is hidden until it's measured, and a hidden element can't take the focus yet
    if (elem && document.activeElement === elem) return;
    if (performance.now() < deadline) requestAnimationFrame(tryFocus);
  }
  requestAnimationFrame(tryFocus);
}
