import {afterEach, beforeAll, beforeEach, describe, expect, it, vi} from 'vitest';
import {flushSync, mount, tick, unmount, type Component} from 'svelte';
import {readable} from 'svelte/store';
import type {StompFieldsHostProps} from './test/StompFieldsHost.svelte';

vi.stubGlobal('matchMedia', (query: string) => ({
  matches: false,
  media: query,
  onchange: null,
  addEventListener: () => {},
  removeEventListener: () => {},
  addListener: () => {},
  removeListener: () => {},
  dispatchEvent: () => false,
}));
vi.stubGlobal(
  'ResizeObserver',
  class {
    observe() {}
    unobserve() {}
    disconnect() {}
  },
);
Element.prototype.scrollIntoView ??= () => {};

const SIX_MINUTES = 6 * 60 * 1000;

function setVisibility(state: DocumentVisibilityState) {
  vi.spyOn(document, 'visibilityState', 'get').mockReturnValue(state);
  document.dispatchEvent(new Event('visibilitychange'));
}

describe('typed edits when the user leaves the page', () => {
  let host: Component<StompFieldsHostProps>;
  let app: ReturnType<typeof mount> | undefined;
  const onplain = vi.fn<(value: string) => void>();
  const onrich = vi.fn<(value: string) => void>();
  const onselect = vi.fn<(values: string[]) => void>();

  // Imported after the stubs: the editors read them when their modules load
  beforeAll(async () => {
    host = (await import('./test/StompFieldsHost.svelte')).default;
  }, 60_000);

  beforeEach(() => {
    vi.useFakeTimers();
  });

  afterEach(async () => {
    if (app) await unmount(app);
    app = undefined;
    document.body.innerHTML = '';
    vi.useRealTimers();
    vi.restoreAllMocks();
    vi.clearAllMocks();
  });

  function render(props: Partial<StompFieldsHostProps> = {}) {
    app = mount(host, {
      target: document.body,
      props: {location: readable({pathname: '/', search: '', state: {}}), onplain, onrich, onselect, ...props},
    });
    flushSync();
    return document.querySelector('input')!;
  }

  // Doesn't flush: the page may be torn down before anything deferred runs
  function type(input: HTMLInputElement, text: string) {
    input.value = text;
    input.dispatchEvent(new InputEvent('input', {bubbles: true}));
  }

  it('saves a plain field before the event handler returns, once', () => {
    type(render(), 'hello world');
    expect(onplain).not.toHaveBeenCalled();

    setVisibility('hidden');
    expect(onplain.mock.calls).toEqual([['hello world']]);

    window.dispatchEvent(new Event('beforeunload'));
    expect(onplain).toHaveBeenCalledTimes(1);
  });

  it('saves when the page closes without having been hidden', () => {
    type(render(), 'hello world');
    window.dispatchEvent(new Event('beforeunload'));
    expect(onplain.mock.calls).toEqual([['hello world']]);
  });

  it("doesn't save again when the user comes back and leaves the field", () => {
    const input = render();
    type(input, 'hello world');
    setVisibility('hidden');
    setVisibility('visible');
    // the browser compares with the value at focus, so it still reports a change
    input.dispatchEvent(new Event('change', {bubbles: true}));
    input.dispatchEvent(new FocusEvent('blur'));
    expect(onplain).toHaveBeenCalledTimes(1);
  });

  it('saves a revert typed after coming back, although the browser reports no change', () => {
    const input = render();
    type(input, 'hello world');
    setVisibility('hidden');
    setVisibility('visible');
    type(input, 'hello');
    input.dispatchEvent(new FocusEvent('blur'));
    expect(onplain.mock.calls).toEqual([['hello world'], ['hello']]);
  });

  it('saves on every hide that has new text', () => {
    const input = render();
    type(input, 'one');
    setVisibility('hidden');
    setVisibility('visible');
    setVisibility('hidden');
    type(input, 'two');
    window.dispatchEvent(new Event('beforeunload'));
    expect(onplain.mock.calls).toEqual([['one'], ['two']]);
  });

  it('saves text typed after the idle timer already ran out', async () => {
    const input = render();
    type(input, 'one');
    vi.advanceTimersByTime(4 * 60 * 1000);
    expect(onplain).not.toHaveBeenCalled();
    vi.advanceTimersByTime(SIX_MINUTES);
    await tick();
    expect(onplain.mock.calls).toEqual([['one']]);

    type(input, 'two'); // soft keyboards send no keypress, so the user still counts as idle
    setVisibility('hidden');
    expect(onplain.mock.calls).toEqual([['one'], ['two']]);
  });

  it('saves nothing when nothing was typed or the page only became visible', () => {
    const input = render();
    setVisibility('hidden');
    setVisibility('visible');
    type(input, 'hello world');
    setVisibility('visible');
    expect(onplain).not.toHaveBeenCalled();
    expect(onrich).not.toHaveBeenCalled();
    expect(onselect).not.toHaveBeenCalled();
  });

  it('saves nothing from read-only fields', () => {
    render({readonly: true});
    setVisibility('hidden');
    window.dispatchEvent(new Event('beforeunload'));
    expect(onplain).not.toHaveBeenCalled();
    expect(onrich).not.toHaveBeenCalled();
    expect(onselect).not.toHaveBeenCalled();
  });

  it('stops listening once the field is gone', async () => {
    type(render(), 'hello world');
    await unmount(app!);
    app = undefined;
    onplain.mockClear();
    setVisibility('hidden');
    expect(onplain).not.toHaveBeenCalled();
  });
});
