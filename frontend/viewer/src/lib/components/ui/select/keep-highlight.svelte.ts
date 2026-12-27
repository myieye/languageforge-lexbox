import {watch} from 'runed';

/**
 * bits-ui highlights the first item whenever items register, then a tick later scrolls to whatever is
 * highlighted. This returns a function that makes a change and undoes only that reset: the highlight as soon as it
 * happens, the scroll position after bits-ui's scroll. Both expire after a frame, leaving the user's own key presses alone.
 */
export function useKeepHighlight(
  root: () => HTMLElement | null,
  getHighlighted: () => string,
  setHighlighted: (value: string) => void,
): (change: () => void) => void {
  let undo: {highlighted: string; scrollTop: number; reset: boolean} | undefined;
  watch(getHighlighted, (highlighted) => {
    if (!undo || undo.reset || highlighted === undo.highlighted) return;
    undo.reset = true;
    if (undo.highlighted) setHighlighted(undo.highlighted);
  });

  return (change) => {
    const saved = (undo = {highlighted: getHighlighted(), scrollTop: root()?.scrollTop ?? 0, reset: false});
    change();
    requestAnimationFrame(() => {
      const list = root();
      if (saved.reset && list) list.scrollTop = saved.scrollTop;
      if (undo === saved) undo = undefined;
    });
  };
}
