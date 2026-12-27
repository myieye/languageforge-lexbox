import {watch} from 'runed';

/**
 * bits-ui highlights the first item whenever items register, then a tick later scrolls to whatever is
 * highlighted. This returns a function that makes a change and undoes only that reset: the highlight as soon as it
 * happens, the scroll position after bits-ui's scroll. Both expire after a frame, leaving the user's own key presses alone.
 * With `keepScroll` off, the list scrolls to the highlight instead.
 */
export function useKeepHighlight(
  root: () => HTMLElement | null,
  getHighlighted: () => string,
  setHighlighted: (value: string) => void,
): (change?: () => void, keepScroll?: boolean) => void {
  let undo: {highlighted: string; scrollTop: number; reset: boolean} | undefined;
  watch(getHighlighted, (highlighted) => {
    if (!undo || undo.reset || highlighted === undo.highlighted) return;
    // Anything but the first item is a key press
    if (highlighted !== root()?.querySelector('[data-command-item]')?.getAttribute('data-value')) return;
    undo.reset = true;
    if (undo.highlighted) setHighlighted(undo.highlighted);
  });

  return (change, keepScroll = true) => {
    const saved = (undo = {highlighted: getHighlighted(), scrollTop: root()?.scrollTop ?? 0, reset: false});
    change?.();
    requestAnimationFrame(() => {
      const list = root();
      // A key press since then has scrolled to its own option
      const moved = saved.highlighted && getHighlighted() !== saved.highlighted;
      if (keepScroll && saved.reset && !moved && list) list.scrollTop = saved.scrollTop;
      if (undo === saved) undo = undefined;
    });
  };
}

/**
 * Calls onKeep when results are added to an unchanged filter, if the option someone moved to is still among them.
 * The first result was highlighted by itself, so there a better one may take over.
 */
export function watchLateResults<T>(
  getResults: () => {filter: string; options: readonly T[]},
  getHighlighted: () => string,
  itemValue: (option: T) => string,
  onKeep: (index: number) => void,
): void {
  // Before the new options register, which is what resets the highlight
  watch.pre(getResults, ({filter, options}, before) => {
    if (!filter || filter !== before?.filter || !before.options.length) return;
    const highlighted = getHighlighted();
    if (highlighted === itemValue(before.options[0])) return;
    const index = options.findIndex((option) => itemValue(option) === highlighted);
    if (index >= 0) onKeep(index);
  });
}
