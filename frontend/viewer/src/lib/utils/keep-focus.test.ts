import {afterEach, beforeEach, describe, expect, it, vi} from 'vitest';

import {keepFocus} from './keep-focus';

// jsdom takes the focus from a moved element without a blur, like WebKit and Firefox
describe('keepFocus', () => {
  const onblur = vi.fn();
  let input: HTMLInputElement;

  beforeEach(() => {
    onblur.mockReset();
    document.body.innerHTML = '<div></div><input value="text"><p></p>';
    input = document.querySelector('input')!;
    input.addEventListener('blur', onblur);
    input.focus();
    input.setSelectionRange(1, 2);
  });
  afterEach(() => {
    document.body.innerHTML = '';
  });

  function move() {
    document.body.prepend(input);
  }

  it('blurs a moved element where the browser does not, then gives focus and caret back', () => {
    keepFocus(() => {
      move();
      expect(document.activeElement).toBe(document.body);
      expect(onblur).not.toHaveBeenCalled();
    });
    expect(onblur).toHaveBeenCalledOnce();
    expect(document.activeElement).toBe(input);
    expect([input.selectionStart, input.selectionEnd]).toEqual([1, 2]);
  });

  it('does not blur it again where the browser does', () => {
    keepFocus(() => {
      input.blur();
      move();
    });
    expect(onblur).toHaveBeenCalledOnce();
    expect(document.activeElement).toBe(input);
  });

  it('leaves the focus where the blur puts it', () => {
    const other = document.body.appendChild(document.createElement('input'));
    input.addEventListener('blur', () => other.focus(), {once: true});
    keepFocus(move);
    expect(document.activeElement).toBe(other);
  });

  it('leaves an element alone that stays, is removed or hands its focus on', () => {
    keepFocus(() => {});
    expect(onblur).not.toHaveBeenCalled();
    keepFocus(() => input.remove());
    expect(onblur).not.toHaveBeenCalled();

    document.body.append(input);
    input.focus();
    const other = document.body.appendChild(document.createElement('input'));
    keepFocus(() => other.focus());
    expect(onblur).toHaveBeenCalledOnce();
    expect(document.activeElement).toBe(other);
  });
});
