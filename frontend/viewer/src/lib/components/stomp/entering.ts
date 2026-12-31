import {isGivingFocusBack} from '$lib/utils/keep-focus';

/** Calls back when the user comes to a field, but not when the window or a moved field only gets its focus back */
export function onEntering(callback: () => void) {
  let windowLeft = false;
  return {
    onfocusout: ({target}: FocusEvent) => {
      windowLeft = document.activeElement === target;
    },
    onfocusin: () => {
      if (!windowLeft && !isGivingFocusBack()) callback();
      windowLeft = false;
    },
  };
}
