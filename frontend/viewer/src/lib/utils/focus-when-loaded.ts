/** Only for a row that never comes: a slow device or a big project can take seconds */
const GIVE_UP_MS = 30_000;

/**
 * Focuses an element that may still be loading, such as a list row that first renders as a skeleton.
 * Stops once the user clicks, scrolls or puts the focus somewhere else.
 */
export function focusWhenLoaded(find: () => HTMLElement | null | undefined): void {
  const deadline = performance.now() + GIVE_UP_MS;
  const focusedBefore = document.activeElement;
  const waiting = new AbortController();
  for (const event of ['pointerdown', 'wheel', 'touchstart']) {
    window.addEventListener(event, () => waiting.abort(), {capture: true, passive: true, signal: waiting.signal});
  }
  function tryFocus() {
    if (waiting.signal.aborted) return;
    const focused = document.activeElement;
    const movedOn = !!focused && focused !== document.body && focused !== focusedBefore;
    const elem = movedOn ? undefined : find();
    elem?.focus({preventScroll: true});
    // A list row is hidden until it's measured, and a hidden element can't take the focus yet
    const done = movedOn || (!!elem && document.activeElement === elem);
    if (done || performance.now() >= deadline) waiting.abort();
    else requestAnimationFrame(tryFocus);
  }
  requestAnimationFrame(tryFocus);
}
