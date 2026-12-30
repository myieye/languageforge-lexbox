import {afterEach, beforeEach, describe, expect, it, vi} from 'vitest';

import {focusWhenLoaded} from './focus-when-loaded';

describe('focusWhenLoaded', () => {
  let row: HTMLElement | undefined;

  function loadRow(): HTMLElement {
    row = document.createElement('button');
    document.body.append(row);
    return row;
  }

  beforeEach(() => {
    vi.useFakeTimers({toFake: ['requestAnimationFrame', 'cancelAnimationFrame', 'performance']});
    row = undefined;
  });
  afterEach(() => {
    vi.useRealTimers();
    document.body.replaceChildren();
  });

  it('focuses a row that takes seconds to load', () => {
    focusWhenLoaded(() => row);
    vi.advanceTimersByTime(8_000);
    loadRow();
    vi.advanceTimersByTime(100);
    expect(document.activeElement).toBe(row);
  });

  it.each(['pointerdown', 'wheel', 'touchstart'])('leaves the focus alone after a %s', (event) => {
    focusWhenLoaded(() => row);
    vi.advanceTimersByTime(100);
    document.body.dispatchEvent(new Event(event, {bubbles: true}));
    loadRow();
    vi.advanceTimersByTime(100);
    expect(document.activeElement).toBe(document.body);
  });

  it('leaves the focus where the user put it', () => {
    const search = document.createElement('input');
    document.body.append(search);
    focusWhenLoaded(() => row);
    vi.advanceTimersByTime(100);
    search.focus();
    loadRow();
    vi.advanceTimersByTime(100);
    expect(document.activeElement).toBe(search);
  });

  it('does nothing more once the row had the focus', () => {
    loadRow().focus();
    focusWhenLoaded(() => row);
    vi.advanceTimersByTime(100);
    row!.blur();
    vi.advanceTimersByTime(100);
    expect(document.activeElement).toBe(document.body);
  });
});
