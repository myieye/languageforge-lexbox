import {tick} from 'svelte';
import {watch} from 'runed';

/** The character a key types, or undefined if it is a shortcut, or Space, which opens a select and picks in a list */
function typedCharacter(e: KeyboardEvent): string | undefined {
  if (e.isComposing || e.key === ' ' || [...e.key].length !== 1) return;
  // Windows reports AltGr, which types special letters on many keyboards, as Ctrl+Alt
  if ((e.ctrlKey || e.altKey || e.metaKey) && !e.getModifierState('AltGraph')) return;
  return e.key;
}

/**
 * Typing on a select filters it, whether it is closed, open without a filter box (a short list), or still opening.
 * `active` is true from then until it closes, so that a short list shows its filter box too.
 *
 * Put `onkeydown` on the trigger and on the list, and pass on `focusFilter` as onOpenAutoFocus.
 */
export function useTypeToFilter({
  isOpen,
  onType,
  filterInput,
}: {
  isOpen: () => boolean;
  /** Adds the character to the filter and opens the select */
  onType: (character: string) => void;
  filterInput: () => HTMLInputElement | null;
}): {readonly active: boolean; onkeydown: (e: KeyboardEvent) => void; focusFilter: () => void} {
  let typed = $state(false);
  watch(isOpen, (open) => {
    if (!open) typed = false;
  });

  function focusFilter() {
    const input = filterInput();
    if (!input) return;
    input.focus();
    // At the end, because the rest of the word is still being typed
    input.setSelectionRange(input.value.length, input.value.length);
  }

  function onkeydown(e: KeyboardEvent) {
    if (e.target === filterInput()) return;
    const character = typedCharacter(e);
    if (!character) return;
    e.preventDefault();
    e.stopPropagation();
    typed = true;
    onType(character);
    void tick().then(focusFilter);
  }

  return {
    get active() {
      return typed;
    },
    onkeydown,
    focusFilter,
  };
}
