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
    if (elem) elem.focus({preventScroll: true});
    else if (performance.now() < deadline) requestAnimationFrame(tryFocus);
  }
  requestAnimationFrame(tryFocus);
}
