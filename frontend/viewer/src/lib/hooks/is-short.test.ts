import {afterEach, describe, expect, it, vi} from 'vitest';

import {IsShort} from './is-short.svelte';

describe('IsShort', () => {
  afterEach(() => {
    vi.unstubAllGlobals();
  });

  it.each([
    ['above a keyboard', {height: 400, scale: 1}, true],
    ['on a phone without a keyboard', {height: 780, scale: 1}, false],
    ['when the user zooms in, though less is visible', {height: 390, scale: 2}, false],
    ['when the user zooms in above a keyboard', {height: 200, scale: 2}, true],
  ])('%s: %o', (_, viewport, expected) => {
    vi.stubGlobal('visualViewport', Object.assign(new EventTarget(), viewport));
    expect(IsShort.value).toBe(expected);
  });

  it('is off in a browser that does not tell', () => {
    vi.stubGlobal('visualViewport', undefined);
    expect(IsShort.value).toBe(false);
  });
});
