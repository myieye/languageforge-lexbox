import {watch} from 'runed';

/**
 * Whether a select had no options yet when it was opened, most likely because they are still loading. Stays true until
 * it closes, so that it can show its filter box all along: one that appears with the options has no focus.
 * `ever` stays true after that, for what mustn't change on closing.
 */
export function useOpenedEmpty(
  isOpen: () => boolean,
  optionCount: () => number,
): {readonly current: boolean; readonly ever: boolean} {
  let openedEmpty = $state(optionCount() === 0);
  let ever = $state(false);
  watch.pre([isOpen, optionCount], ([open, count]) => {
    if (!open) openedEmpty = count === 0;
    else if (openedEmpty) ever = true;
  });
  return {
    get current() {
      return openedEmpty;
    },
    get ever() {
      return ever;
    },
  };
}
