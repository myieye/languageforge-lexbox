import {flushSync} from 'svelte';
import {describe, expect, it, vi} from 'vitest';
import {useOpenedEmpty} from './opened-empty.svelte';

function setup(initialCount: number) {
  let open = $state(false);
  let count = $state(initialCount);
  const optionCount = vi.fn(() => count);
  let openedEmpty!: ReturnType<typeof useOpenedEmpty>;
  const cleanup = $effect.root(() => {
    openedEmpty = useOpenedEmpty(() => open, optionCount);
  });
  flushSync();
  return {
    optionCount,
    openedEmpty,
    cleanup,
    set: (values: {open?: boolean; count?: number}) => {
      open = values.open ?? open;
      count = values.count ?? count;
      flushSync();
    },
  };
}

describe('useOpenedEmpty', () => {
  it('leaves the options alone until it opens, because reading them can load them', () => {
    const {set, optionCount, cleanup} = setup(0);
    set({count: 1});
    expect(optionCount).not.toHaveBeenCalled();
    set({open: true});
    expect(optionCount).toHaveBeenCalledOnce();
    cleanup();
  });

  it('stays true until it closes when the options come after opening', () => {
    const {set, openedEmpty, cleanup} = setup(0);
    set({open: true});
    set({count: 3});
    expect(openedEmpty.current).toBe(true);
    set({open: false});
    expect(openedEmpty.current).toBe(false);
    expect(openedEmpty.ever).toBe(true);
    set({open: true});
    expect(openedEmpty.current).toBe(false);
    cleanup();
  });

  it('is false when the options were there first', () => {
    const {set, openedEmpty, cleanup} = setup(3);
    set({open: true});
    set({count: 0});
    expect(openedEmpty.current).toBe(false);
    expect(openedEmpty.ever).toBe(false);
    cleanup();
  });
});
