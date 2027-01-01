/** Sent to an editor that isn't a plain input. The editor calls preventDefault once it has inserted the text. */
export const INSERT_TEXT_EVENT = 'insert-text';

/** Types text at the cursor of the focused field: replaces the selection, can be undone and counts as an edit. */
export function insertTextAtCursor(text: string): void {
  const field = document.activeElement;
  if (!field) return;
  const event = new CustomEvent<string>(INSERT_TEXT_EVENT, {detail: text, cancelable: true});
  if (!field.dispatchEvent(event)) return;
  // Deprecated, but nothing else keeps the browser's own undo working. Assigning the value clears it.
  document.execCommand('insertText', false, text);
}

/**
 * Makes the browser accept the word that a phone keyboard is still composing. Otherwise the keyboard's next letter
 * could replace that word, and end up before a text inserted in the meantime. Only losing the focus does this.
 * Nobody else learns of it, so that nothing is saved or moved.
 */
export function endComposition(): void {
  const field = document.activeElement;
  if (!(field instanceof HTMLElement)) return;
  const selection = window.getSelection();
  const range = field.isContentEditable && selection?.rangeCount ? selection.getRangeAt(0).cloneRange() : undefined;
  const hide = (event: Event) => event.stopImmediatePropagation();
  const types = ['blur', 'focusout', 'change', 'focus', 'focusin'];
  types.forEach((type) => window.addEventListener(type, hide, {capture: true}));
  field.blur();
  field.focus({preventScroll: true});
  types.forEach((type) => window.removeEventListener(type, hide, {capture: true}));
  if (!range) return;
  selection?.removeAllRanges();
  selection?.addRange(range);
}
