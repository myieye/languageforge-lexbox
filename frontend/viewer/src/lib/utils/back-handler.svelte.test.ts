import {afterEach, describe, expect, it, vi} from 'vitest';
import {flushSync, mount, unmount} from 'svelte';

import {useBackHandler} from './back-handler.svelte';

describe('useBackHandler', () => {
  afterEach(() => {
    vi.useRealTimers();
    vi.restoreAllMocks();
  });

  // A busy WebKit can take seconds to deliver popstate
  it.each([200, 3000])('a layer that opens as another closes stays open when popstate comes after %i ms', async (popstateDelay) => {
    vi.useFakeTimers();
    const back = history.back.bind(history);
    vi.spyOn(history, 'back').mockImplementation(() => void setTimeout(back, popstateDelay));
    const popstates = vi.fn();
    window.addEventListener('popstate', popstates);
    const layers = $state({dialog: true, question: false});
    const onBack = vi.fn(() => (layers.question = false));
    function layersWithBack() {
      useBackHandler({addToStack: () => layers.dialog, onBack, key: 'dialog'});
      useBackHandler({addToStack: () => layers.question, onBack, key: 'question'});
      return {};
    }
    const component = mount(layersWithBack, {target: document.body, context: new Map()});
    flushSync();
    await vi.advanceTimersByTimeAsync(10);

    layers.dialog = false;
    layers.question = true;
    flushSync();
    await vi.advanceTimersByTimeAsync(popstateDelay + 100);

    expect(popstates).toHaveBeenCalledOnce();
    expect(onBack).not.toHaveBeenCalled();
    expect(history.state).toMatchObject({key: 'question'});

    back();
    await vi.advanceTimersByTimeAsync(100);
    expect(onBack).toHaveBeenCalledOnce();
    window.removeEventListener('popstate', popstates);
    await unmount(component);
  });
});
