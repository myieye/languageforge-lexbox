import {watch} from 'runed';

/**
 * Whether a select had no options yet when it was opened, most likely because they are still loading. Stays true until
 * it closes, so that it can show its filter box all along: one that appears with the options has no focus.
 */
export function useOpenedEmpty(isOpen: () => boolean, optionCount: () => number): {readonly current: boolean} {
  let openedEmpty = $state(optionCount() === 0);
  watch.pre([isOpen, optionCount], ([open, count]) => {
    if (!open) openedEmpty = count === 0;
  });
  return {
    get current() {
      return openedEmpty;
    },
  };
}
