const CONTROLS = 'input, [contenteditable="true"], [role="combobox"]';

/** A box in a word's editor, described so that the same box can be found in another word. */
export interface FieldPlace {
  fieldId: string;
  /** Which of the field's boxes: it has one per writing system */
  index: number;
}

function controlsOf(field: Element): HTMLElement[] {
  return [...field.querySelectorAll<HTMLElement>(CONTROLS)];
}

/** The box with the focus, if that is in the editor. Buttons don't count: they do something, instead of being filled in. */
export function focusedField(editor: HTMLElement | null): FieldPlace | undefined {
  const focused = document.activeElement;
  if (!(focused instanceof HTMLElement) || !editor?.contains(focused)) return;
  const field = focused.closest<HTMLElement>('[data-field-id]');
  const index = field ? controlsOf(field).indexOf(focused) : -1;
  if (!field?.dataset.fieldId || index < 0) return;
  return {fieldId: field.dataset.fieldId, index};
}

/** The first one, so for a field of a meaning the one in the first meaning. */
export function findField(editor: HTMLElement | null, {fieldId, index}: FieldPlace): HTMLElement | undefined {
  for (const field of editor?.querySelectorAll(`[data-field-id="${fieldId}"]`) ?? []) {
    const control = controlsOf(field)[index];
    if (control) return control;
  }
}
