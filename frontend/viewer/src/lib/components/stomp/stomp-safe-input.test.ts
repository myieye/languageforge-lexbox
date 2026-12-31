import {flushSync, mount, unmount} from 'svelte';
import {afterEach, beforeEach, describe, expect, it, vi} from 'vitest';

import {keepFocus} from '$lib/utils/keep-focus';
import StompInputHost from './test/StompInputHost.svelte';

// jsdom removes a focused field without a blur, like WebKit and Firefox
describe('StompSafeInput', () => {
  const onchange = vi.fn();
  let host: ReturnType<typeof mount<{onchange: (value: string) => void}, {remove: () => void}>>;

  beforeEach(() => {
    onchange.mockReset();
    host = mount(StompInputHost, {target: document.body, props: {onchange}});
    flushSync();
    const input = document.querySelector('input')!;
    input.focus();
    input.value = 'typed';
    input.dispatchEvent(new Event('input', {bubbles: true}));
  });
  afterEach(() => {
    document.body.innerHTML = '';
  });

  it('saves what was typed when it is removed while focused, once', async () => {
    await unmount(host);
    expect(onchange.mock.calls).toEqual([['typed']]);
  });

  it('leaves the text to a refresh that removes it', () => {
    keepFocus(() => host.remove());
    expect(document.querySelector('input')).toBeNull();
    expect(onchange).not.toHaveBeenCalled();
  });

  it('leaves it to that refresh too where the browser sends a blur', () => {
    keepFocus(() => {
      document.querySelector('input')!.blur(); // Chromium does it while removing
      host.remove();
    });
    expect(onchange).not.toHaveBeenCalled();
  });
});
