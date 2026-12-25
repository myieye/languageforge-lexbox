import {flushSync} from 'svelte';

let givingBack = false;
let afterMove: (() => void)[] | undefined;

/** Whether a field gets its focus back rather than being entered, so it should leave its selection alone. */
export function isGivingFocusBack(): boolean {
  return givingBack;
}

/** Whether a change of keepFocus is being made. */
export function isKeepingFocus(): boolean {
  return !!afterMove;
}

/**
 * For what a field does on blur. A moved field is blurred halfway through the change, when it may still be bound to the
 * object from before it: what is saved then is lost. So this waits until the change is done.
 */
export function onceMoved(action: () => void): void {
  if (afterMove) afterMove.push(action);
  else action();
}

/**
 * Makes a change that may move the focused element to another place in the page. The browser takes the focus away from
 * an element that is moved; this gives it back, with the caret where it was. Only Chromium says so with a blur, so the
 * element gets one here in other browsers. It then saves what was typed in all of them.
 */
export function keepFocus(change: () => void): void {
  const focused = document.activeElement;
  const giveSelectionBack = rememberSelection(focused);
  const actions: (() => void)[] = (afterMove = []);
  let blurred = false;
  function onBlur() {
    blurred = true;
  }
  focused?.addEventListener('blur', onBlur);
  try {
    flushSync(change);
  } finally {
    afterMove = undefined;
    focused?.removeEventListener('blur', onBlur);
  }
  const wasMoved = focused instanceof HTMLElement && focused.isConnected && document.activeElement === document.body;
  if (wasMoved && !blurred) focused.dispatchEvent(new FocusEvent('blur'));
  actions.forEach((action) => action());
  if (!wasMoved || document.activeElement !== document.body) return;
  givingBack = true;
  try {
    focused.focus({preventScroll: true});
  } finally {
    givingBack = false;
  }
  giveSelectionBack();
}

function rememberSelection(element: Element | null): () => void {
  if (element instanceof HTMLInputElement || element instanceof HTMLTextAreaElement) {
    const {selectionStart, selectionEnd, selectionDirection} = element;
    // null for e.g. a checkbox
    return () => selectionStart !== null && element.setSelectionRange(selectionStart, selectionEnd, selectionDirection ?? undefined);
  }
  const selection = getSelection();
  if (!selection) return () => {};
  const {anchorNode, anchorOffset, focusNode, focusOffset} = selection;
  return () => {
    if (!anchorNode?.isConnected || !focusNode?.isConnected || !element?.contains(anchorNode)) return;
    // The change may have shortened the text
    selection.setBaseAndExtent(anchorNode, offsetIn(anchorNode, anchorOffset), focusNode, offsetIn(focusNode, focusOffset));
  };
}

function offsetIn(node: Node, offset: number): number {
  return Math.min(offset, node instanceof Text ? node.length : node.childNodes.length);
}
