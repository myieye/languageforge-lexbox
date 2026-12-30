/** Sent to an editor that isn't a plain input. The editor calls preventDefault once it has inserted the text. */
export const INSERT_TEXT_EVENT = 'insert-text';

/** Types text at the cursor of the focused field: replaces the selection, can be undone and counts as an edit. */
export function insertTextAtCursor(text: string): void {
  const field = document.activeElement;
  if (!field) return;
  const event = new CustomEvent<string>(INSERT_TEXT_EVENT, {detail: text, cancelable: true});
  if (!field.dispatchEvent(event)) return;
  // Deprecated, but nothing else keeps the browser's own undo working. Assigning the value clears it.
  // eslint-disable-next-line @typescript-eslint/no-deprecated
  document.execCommand('insertText', false, text);
}
