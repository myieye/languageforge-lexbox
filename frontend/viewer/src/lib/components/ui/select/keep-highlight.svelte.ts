import {watch} from 'runed';

/**
 * bits-ui highlights the first item whenever items register, then a tick later scrolls to whatever is
 * highlighted. This returns a function that makes a change and undoes only that reset: the highlight as soon as it
 * happens, the scroll position after bits-ui's scroll. A key press can come before the next frame too; it moves the
 * highlight elsewhere, which ends the undo, or the list would scroll away from the option the user just reached.
 * With `keepScroll` off, the list scrolls to the highlight instead.
 */
export function useKeepHighlight(
  root: () => HTMLElement | null,
  getHighlighted: () => string,
  setHighlighted: (value: string) => void,
): (change?: () => void, keepScroll?: boolean) => void {
  let undo: {highlighted: string; scrollTop: number; reset: boolean} | undefined;
  watch(getHighlighted, (highlighted) => {
    if (!undo || highlighted === undo.highlighted) return;
    const firstItem = root()?.querySelector('[data-command-item]')?.getAttribute('data-value');
    if (undo.reset || highlighted !== firstItem) {
      undo = undefined;
      return;
    }
    undo.reset = true;
    if (undo.highlighted) setHighlighted(undo.highlighted);
  });

  return (change, keepScroll = true) => {
    const saved = (undo = {highlighted: getHighlighted(), scrollTop: root()?.scrollTop ?? 0, reset: false});
    change?.();
    requestAnimationFrame(() => {
      if (undo !== saved) return;
      const list = root();
      if (keepScroll && saved.reset && list) list.scrollTop = saved.scrollTop;
      undo = undefined;
    });
  };
}

/**
 * Calls onKeep when results are added to an unchanged filter, if the option someone moved to is still among them.
 * The first result was highlighted by itself, so there a better one may take over.
 * Reads the results only while there is a filter: a picker that is still closed mustn't load its options.
 */
export function watchLateResults<T>(
  getFilter: () => string,
  getOptions: () => readonly T[],
  getHighlighted: () => string,
  itemValue: (option: T) => string,
  onKeep: (index: number) => void,
): void {
  // Before the new options register, which is what resets the highlight
  watch.pre(
    [getFilter, () => (getFilter() ? getOptions() : [])],
    ([filter, options], [filterBefore, optionsBefore]) => {
      if (!filter || filter !== filterBefore || !optionsBefore?.length) return;
      const highlighted = getHighlighted();
      if (highlighted === itemValue(optionsBefore[0])) return;
      const index = options.findIndex((option) => itemValue(option) === highlighted);
      if (index >= 0) onKeep(index);
    },
  );
}
