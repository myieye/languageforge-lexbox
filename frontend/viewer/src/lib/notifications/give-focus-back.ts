let watching: MutationObserver | undefined;

/**
 * Closing a message removes the button that has the focus. Then a screen reader would start at the top of the page,
 * and what is typed next would go nowhere, or start a shortcut. So the focus goes back to where it was before the messages.
 * Sonner means to do this itself, but listens for `focus` on the list, which doesn't bubble.
 * @param event the `focusin` of the list with the messages
 */
export function giveFocusBack({currentTarget, relatedTarget: before, target}: FocusEvent & {currentTarget: HTMLElement}): void {
  const list: HTMLElement = currentTarget;
  // Nothing: the whole window got the focus back
  if (!before || list.contains(before as Node)) return;
  watching?.disconnect();
  // On a phone the keyboard would open over the page
  const isTouch = !window.matchMedia('(hover: hover)').matches && !(target as Element).matches(':focus-visible');
  if (!(before instanceof HTMLElement) || !list.parentElement || isTouch) return;
  const observer = watching = new MutationObserver(() => {
    const focused = document.activeElement;
    if (focused && list.contains(focused)) return;
    observer.disconnect();
    if ((!focused || focused === document.body) && before.isConnected) before.focus({preventScroll: true});
  });
  // The user went on somewhere else, perhaps to where nothing takes the focus
  list.addEventListener('focusout', ({target, relatedTarget}) => {
    if (list.contains(relatedTarget as Node | null) || !document.hasFocus()) return;
    // Some browsers say this just before they remove it
    queueMicrotask(() => {
      if ((target as Element).isConnected) observer.disconnect();
    });
  });
  // The list goes with the last message
  observer.observe(list.parentElement, {childList: true, subtree: true});
}
