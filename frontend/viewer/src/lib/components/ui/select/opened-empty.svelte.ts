import {watch} from 'runed';

/**
 * Whether a select had no options yet when it was opened, most likely because they are still loading. Stays true until
 * it closes, so that it can show its filter box all along: one that appears with the options has no focus.
 * `ever` stays true after that, for what mustn't change on closing.
 *
 * Counts the options only when it opens or somebody asks: just reading them can load a long list, and a word has many selects.
 */
export function useOpenedEmpty(
  isOpen: () => boolean,
  optionCount: () => number,
): {readonly current: boolean; readonly ever: boolean} {
  // Undefined while closed
  let openedEmpty = $state<boolean>();
  let ever = $state(false);
  watch.pre(isOpen, (open) => {
    openedEmpty = open ? optionCount() === 0 : undefined;
    if (openedEmpty) ever = true;
  });
  return {
    get current() {
      return openedEmpty ?? optionCount() === 0;
    },
    get ever() {
      return ever;
    },
  };
}
