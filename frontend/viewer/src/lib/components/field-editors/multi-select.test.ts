import {afterEach, beforeAll, describe, expect, it, vi} from 'vitest';
import {flushSync, mount, unmount, type Component} from 'svelte';
import {SvelteMap} from 'svelte/reactivity';

vi.stubGlobal('matchMedia', (query: string) => ({
  matches: false,
  media: query,
  addEventListener: () => {},
  removeEventListener: () => {},
}));
vi.stubGlobal(
  'ResizeObserver',
  class {
    observe() {}
    unobserve() {}
    disconnect() {}
  },
);
vi.stubGlobal(
  'IntersectionObserver',
  class {
    observe() {}
    unobserve() {}
    disconnect() {}
  },
);
Element.prototype.scrollIntoView ??= () => {};

type Item = {id: string; name: string};
type Props = {values: Item[]; options: Item[]; readonly?: boolean; sortValuesBy?: 'optionOrder'};

describe('MultiSelect with values that were renamed since they were chosen', () => {
  let multiSelect: Component<Props & {idSelector: 'id'; labelSelector: 'name'}>;
  let app: ReturnType<typeof mount> | undefined;

  beforeAll(async () => {
    multiSelect = (await import('./multi-select.svelte')).default;
  }, 60_000);

  afterEach(() => {
    if (app) void unmount(app);
    app = undefined;
    document.body.innerHTML = '';
  });

  function show(props: Props) {
    app = mount(multiSelect, {
      target: document.body,
      // not a spread, which would read a getter only once
      props: Object.defineProperties(
        {idSelector: 'id', labelSelector: 'name'} as Props & {idSelector: 'id'; labelSelector: 'name'},
        Object.getOwnPropertyDescriptors(props),
      ),
    });
    flushSync();
  }

  function badges(): string[] {
    return [...document.querySelectorAll('[data-slot="badge"]:not(.invisible)')].map((e) => e.textContent.trim());
  }

  function open() {
    document.querySelector<HTMLElement>('[role="combobox"]')!.click();
    flushSync();
  }

  function listed(): string[] {
    return [...document.querySelectorAll('[role="option"]')].map((e) => e.getAttribute('aria-label') ?? '');
  }

  it.each([true, false])('shows the new name (readonly: %s)', (readonly) => {
    show({values: [{id: '1', name: 'old'}], options: [{id: '1', name: 'new'}], readonly});
    expect(badges()).toEqual(['new']);
  });

  it('shows the new name once the list arrives after the word', () => {
    const lists = new SvelteMap<string, Item[]>();
    show({
      values: [{id: '1', name: 'old'}],
      get options() {
        return lists.get('current') ?? [];
      },
    });
    expect(badges()).toEqual(['old']);
    lists.set('current', [{id: '1', name: 'new'}]);
    flushSync();
    expect(badges()).toEqual(['new']);
  });

  it('shows the name kept on the word when the item is gone', () => {
    show({
      values: [
        {id: '1', name: 'old'},
        {id: '2', name: 'deleted'},
      ],
      options: [{id: '1', name: 'new'}],
    });
    expect(badges()).toEqual(['new', 'deleted']);
  });

  it('sorts by the place of the renamed item in the list', () => {
    show({
      values: [
        {id: '1', name: 'a'},
        {id: '2', name: 'b'},
      ],
      options: [
        {id: '2', name: 'b'},
        {id: '1', name: 'z'},
      ],
      sortValuesBy: 'optionOrder',
    });
    expect(badges()).toEqual(['b', 'z']);
  });

  it('lists the new name under Selected in a long list, once', () => {
    const options = Array.from({length: 40}, (_, i) => ({id: `${i}`, name: `item ${i}`}));
    show({values: [{id: '35', name: 'old'}], options});
    open();
    expect(listed()[0]).toBe('item 35');
    expect(listed()).not.toContain('old');
    expect(new Set(listed()).size).toBe(listed().length);
  });

  it('keeps the copy on the word as it is', () => {
    const values = [{id: '1', name: 'old'}];
    show({values, options: [{id: '1', name: 'new'}]});
    expect(values).toEqual([{id: '1', name: 'old'}]);
  });
});
