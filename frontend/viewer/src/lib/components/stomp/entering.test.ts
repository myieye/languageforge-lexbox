import {afterEach, beforeEach, describe, expect, it, vi} from 'vitest';

import {keepFocus} from '$lib/utils/keep-focus';
import {onEntering} from './entering';

describe('onEntering', () => {
  const onEnter = vi.fn();
  let input: HTMLInputElement;

  beforeEach(() => {
    onEnter.mockReset();
    document.body.innerHTML = '<div><input></div><p></p>';
    input = document.querySelector('input')!;
    const {onfocusin, onfocusout} = onEntering(onEnter);
    input.addEventListener('focusin', onfocusin);
    input.addEventListener('focusout', onfocusout);
    input.focus();
  });
  afterEach(() => {
    document.body.innerHTML = '';
  });

  it('is called each time the user comes to the field', () => {
    expect(onEnter).toHaveBeenCalledTimes(1);
    input.blur();
    input.focus();
    expect(onEnter).toHaveBeenCalledTimes(2);
  });

  it('is not called when the window gets its focus back', () => {
    // The field stays the active element of a window that is left
    input.dispatchEvent(new FocusEvent('focusout', {bubbles: true}));
    input.dispatchEvent(new FocusEvent('focusin', {bubbles: true}));
    expect(onEnter).toHaveBeenCalledTimes(1);
    input.blur();
    input.focus();
    expect(onEnter).toHaveBeenCalledTimes(2);
  });

  it('is not called when the field is moved', () => {
    keepFocus(() => document.querySelector('p')!.append(input));
    expect(document.activeElement).toBe(input);
    expect(onEnter).toHaveBeenCalledTimes(1);
  });
});
