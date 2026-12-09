import {afterEach, describe, expect, it, vi} from 'vitest';

import {SelectedEntryFollower} from './selected-entry-follower.svelte';
import type {EntryResults} from '$lib/services/entry-loader-service.svelte';
import {flushSync} from 'svelte';

const ROW_HEIGHT = 50;
const VIEWPORT_HEIGHT = 300;

let cleanup: (() => void) | undefined;
afterEach(() => {
  cleanup?.();
  cleanup = undefined;
});

async function settle(): Promise<void> {
  flushSync();
  await new Promise(resolve => setTimeout(resolve));
  flushSync();
}

async function setup(entryCount = 100) {
  let ids = Array.from({length: entryCount}, (_, i) => `e${i}`);
  let scrollOffset = 0;
  const state = $state({selectedEntryId: undefined as string | undefined, search: '', loading: true});
  let results = $state.raw<EntryResults>();
  let latestRefreshId = 0;

  /** What the real loader swaps in when a refresh lands; `loadedIds` are the rows it reloaded. */
  function newResults(loadedIds: string[] = [], refreshId = ++latestRefreshId): EntryResults {
    return {
      query: {search: state.search, sort: undefined, gridifyFilter: undefined, matchDiacritics: false},
      count: ids.length,
      entries: new Map(),
      indexById: new Map(loadedIds.map(id => [id, ids.indexOf(id)])),
      refreshId,
    };
  }

  const list = {
    getScrollOffset: () => scrollOffset,
    getViewportSize: () => VIEWPORT_HEIGHT,
    getItemOffset: (index: number) => index * ROW_HEIGHT,
    getItemSize: () => ROW_HEIGHT,
    scrollTo: vi.fn((offset: number) => { scrollOffset = offset; }),
    scrollToIndex: vi.fn((index: number) => { scrollOffset = index * ROW_HEIGHT; }),
  };
  const loader = {
    get loading() { return state.loading; },
    get results() { return results; },
    get latestRefreshId() { return latestRefreshId; },
    getOrLoadEntryIndex: vi.fn((id: string) => Promise.resolve(ids.indexOf(id))),
  };
  const elem = document.createElement('div');

  let follower!: SelectedEntryFollower;
  cleanup = $effect.root(() => {
    follower = new SelectedEntryFollower({
      list: () => list,
      loader: () => loader,
      selectedEntryId: () => state.selectedEntryId,
      searchKey: () => state.search,
    });
    return follower.listenForUserScrollInput(elem);
  });

  async function load(change: {search?: string, ids?: string[]} = {}) {
    state.loading = true;
    if (change.search !== undefined) state.search = change.search;
    await settle();
    if (change.ids) ids = change.ids;
    results = newResults();
    state.loading = false;
    await settle();
  }

  async function select(id: string) {
    state.selectedEntryId = id;
    await settle();
  }

  async function userScrollTo(offset: number) {
    elem.dispatchEvent(new Event('wheel'));
    scrollOffset = offset;
    follower.onLayoutChange();
    follower.onScrollEnd();
    await settle();
  }

  /** A data change: the loader refreshes without going through `loading`. */
  async function dataChange(change: {ids: string[], loadedIds?: string[]}, selectedMayHaveMoved: boolean) {
    if (selectedMayHaveMoved) follower.selectedMayMove();
    ids = change.ids;
    results = newResults(change.loadedIds);
    await settle();
  }

  /** A refresh the list didn't ask for lands. */
  function replaceResults() {
    results = newResults();
  }

  /** A refresh starts now and lands when `land` is called. */
  function startRefresh() {
    const refreshId = ++latestRefreshId;
    return {land: () => results = newResults([], refreshId)};
  }

  async function ownScrollEnds() {
    follower.onScrollEnd();
    await settle();
  }

  await load();
  loader.getOrLoadEntryIndex.mockClear();
  return {follower, list, loader, elem, state, load, select, userScrollTo, dataChange, replaceResults, startRefresh, ownScrollEnds,
    scrollOffset: () => scrollOffset};
}

function entryIds(count: number, first = 0): string[] {
  return Array.from({length: count}, (_, i) => `e${i + first}`);
}

describe('SelectedEntryFollower', () => {
  it('centers a newly selected entry that is far off screen', async () => {
    const {list, select} = await setup();
    await select('e50');
    expect(list.scrollToIndex).toHaveBeenCalledExactlyOnceWith(50, {align: 'center'});
  });

  it('leaves the list alone when the newly selected entry is already visible', async () => {
    const {list, select} = await setup();
    await select('e3');
    expect(list.scrollToIndex).not.toHaveBeenCalled();
  });

  it('offers Show selected once the entry is scrolled off screen, and scrolls back to it', async () => {
    const {follower, list, select, userScrollTo, ownScrollEnds} = await setup();
    await select('e3');
    expect(follower.showSelectedDirection).toBeUndefined();
    await userScrollTo(1000);
    expect(follower.showSelectedDirection).toBe('above');

    expect(await follower.showSelected()).toBe(true);
    expect(list.scrollToIndex).toHaveBeenCalledExactlyOnceWith(3, {align: 'center'});
    await ownScrollEnds();
    expect(follower.showSelectedDirection).toBeUndefined();
  });

  it('does not offer Show selected while its own scroll to the entry is under way', async () => {
    const {follower, list, select} = await setup();
    // the offset only catches up when the scroll ends
    list.scrollToIndex.mockImplementation(() => {});
    await select('e50');
    expect(list.scrollToIndex).toHaveBeenCalledOnce();
    expect(follower.showSelectedDirection).toBeUndefined();
  });

  it('offers Show selected again when its own scroll never moved the list', async () => {
    const {follower, list, select} = await setup();
    list.scrollToIndex.mockImplementation(() => {});
    await select('e50');
    await new Promise(resolve => setTimeout(resolve, 400));
    flushSync();
    expect(follower.showSelectedDirection).toBe('below');
  });

  it('keeps the last decision when a load starts during its own scroll', async () => {
    const {list, load, select, ownScrollEnds, userScrollTo} = await setup();
    await select('e3');
    await userScrollTo(2000);
    // a scroll to the entry whose offset hasn't caught up yet still reads as off screen
    list.scrollToIndex.mockImplementation(() => {});
    await select('e60');
    list.scrollToIndex.mockClear();
    await load({ids: entryIds(80)});
    expect(list.scrollToIndex).toHaveBeenCalledExactlyOnceWith(60, {align: 'center'});
    await ownScrollEnds();
  });

  it('reports that there is nothing to show when the entry is not in the results', async () => {
    const {follower, load, select} = await setup();
    await select('e3');
    await load({ids: entryIds(40, 30)});
    expect(await follower.showSelected()).toBe(false);
    expect(follower.showSelectedDirection).toBeUndefined();
  });

  it('keeps an on-screen entry in view after a filter load', async () => {
    const {list, load, select, ownScrollEnds} = await setup();
    await select('e50');
    await ownScrollEnds();
    list.scrollToIndex.mockClear();
    await load({ids: entryIds(40, 30)});
    expect(list.scrollToIndex).toHaveBeenCalledExactlyOnceWith(20, {align: 'center'});
  });

  it('goes to the top after a filter load when the entry was scrolled off screen', async () => {
    const {list, load, select, userScrollTo, scrollOffset} = await setup();
    await select('e3');
    await userScrollTo(2000);
    await load({ids: entryIds(80)});
    expect(list.scrollToIndex).not.toHaveBeenCalled();
    expect(scrollOffset()).toBe(0);

    // and stays off the entry on later loads
    await userScrollTo(1000);
    await load({ids: entryIds(60)});
    expect(list.scrollToIndex).not.toHaveBeenCalled();
    expect(scrollOffset()).toBe(0);
  });

  it('goes to the top after a filter load that drops the entry from the results', async () => {
    const {list, load, select, ownScrollEnds, scrollOffset} = await setup();
    await select('e50');
    await ownScrollEnds();
    list.scrollToIndex.mockClear();
    await load({ids: entryIds(40)});
    expect(scrollOffset()).toBe(0);

    await ownScrollEnds();
    await load({ids: entryIds(100)});
    expect(list.scrollToIndex).not.toHaveBeenCalled();
    expect(scrollOffset()).toBe(0);
  });

  it('shows an entry selected while a load is under way once the load ends', async () => {
    const {list, state, select, load} = await setup();
    state.loading = true;
    await select('e50');
    expect(list.scrollToIndex).not.toHaveBeenCalled();
    await load();
    expect(list.scrollToIndex).toHaveBeenCalledExactlyOnceWith(50, {align: 'center'});
  });

  it('starts a new search at the top and offers Show selected when the entry is further down', async () => {
    const {follower, list, load, select, ownScrollEnds, scrollOffset} = await setup();
    await select('e50');
    await ownScrollEnds();
    list.scrollToIndex.mockClear();
    await load({search: 'e'});
    expect(scrollOffset()).toBe(0);
    expect(list.scrollToIndex).not.toHaveBeenCalled();
    await ownScrollEnds();
    expect(follower.showSelectedDirection).toBe('below');

    await load({search: ''});
    expect(scrollOffset()).toBe(0);
    expect(list.scrollToIndex).not.toHaveBeenCalled();
    expect(follower.showSelectedDirection).toBe('below');
  });

  it('shows the entry in context when a search it was selected in is cleared', async () => {
    const {list, load, select} = await setup();
    await load({search: 'e5', ids: ['e5', 'e50', 'e51']});
    await select('e50');
    expect(list.scrollToIndex).not.toHaveBeenCalled();
    await load({search: '', ids: entryIds(100)});
    expect(list.scrollToIndex).toHaveBeenCalledExactlyOnceWith(50, {align: 'center'});
  });

  it('leaves the list alone when the user scrolls during the index lookup', async () => {
    const {list, loader, elem, select} = await setup();
    const lookup = Promise.withResolvers<number>();
    loader.getOrLoadEntryIndex.mockReturnValueOnce(lookup.promise);
    await select('e50');
    elem.dispatchEvent(new Event('wheel'));
    lookup.resolve(50);
    await settle();
    expect(list.scrollToIndex).not.toHaveBeenCalled();
  });

  it('ignores a late lookup for an entry that is no longer selected', async () => {
    const {list, loader, select} = await setup();
    const lookup = Promise.withResolvers<number>();
    loader.getOrLoadEntryIndex.mockReturnValueOnce(lookup.promise);
    await select('e50');
    await select('e60');
    lookup.resolve(50);
    await settle();
    expect(list.scrollToIndex).toHaveBeenCalledExactlyOnceWith(60, {align: 'center'});
  });

  it('looks the index up again when a data change lands during the lookup', async () => {
    const {list, loader, replaceResults, select} = await setup();
    const lookup = Promise.withResolvers<number>();
    loader.getOrLoadEntryIndex.mockReturnValueOnce(lookup.promise);
    await select('e50');
    replaceResults();
    // what the real loader answers once a refresh has replaced the results it asked about
    lookup.resolve(-1);
    await settle();
    expect(list.scrollToIndex).toHaveBeenCalledExactlyOnceWith(50, {align: 'center'});
  });

  describe('after a data change', () => {
    it('does not look the index up again when the selected entry did not change', async () => {
      const {follower, loader, select, userScrollTo, dataChange} = await setup();
      await select('e3');
      await userScrollTo(1000);
      loader.getOrLoadEntryIndex.mockClear();

      await dataChange({ids: ['new', ...entryIds(100)]}, false);
      expect(loader.getOrLoadEntryIndex).not.toHaveBeenCalled();
      expect(follower.showSelectedDirection).toBe('above');
    });

    it('takes the index from the reloaded rows when the selected entry is among them', async () => {
      const {follower, loader, select, userScrollTo, dataChange} = await setup();
      await select('e30');
      await userScrollTo(0);
      expect(follower.showSelectedDirection).toBe('below');
      loader.getOrLoadEntryIndex.mockClear();

      await dataChange({ids: entryIds(70, 28), loadedIds: entryIds(50, 28)}, false);
      expect(loader.getOrLoadEntryIndex).not.toHaveBeenCalled();
      // e30 is now the third row
      expect(follower.showSelectedDirection).toBeUndefined();
    });

    it('follows an on-screen selected entry that moved', async () => {
      const {list, select, dataChange} = await setup();
      await select('e3');
      await dataChange({ids: [...entryIds(100).filter(id => id !== 'e3'), 'e3']}, true);
      expect(list.scrollToIndex).toHaveBeenCalledExactlyOnceWith(99, {align: 'center'});
    });

    it('waits for a refresh that started after the change', async () => {
      const {follower, list, select, startRefresh, dataChange} = await setup();
      await select('e3');
      const moved = [...entryIds(100).filter(id => id !== 'e3'), 'e3'];
      // already running when the data changed, so it may not include the move
      const running = startRefresh();
      follower.selectedMayMove();
      running.land();
      await settle();
      expect(list.scrollToIndex).not.toHaveBeenCalled();

      await dataChange({ids: moved}, false);
      expect(list.scrollToIndex).toHaveBeenCalledExactlyOnceWith(99, {align: 'center'});
    });

    it('ignores a data change that lands after the selection changed', async () => {
      const {follower, list, loader, select, dataChange} = await setup();
      await select('e3');
      follower.selectedMayMove();
      await select('e4');
      // the change moved e4 far away
      loader.getOrLoadEntryIndex.mockResolvedValue(90);
      await dataChange({ids: entryIds(100)}, false);
      expect(list.scrollToIndex).not.toHaveBeenCalled();
    });

    it('stays put when the selected entry moved while scrolled off screen', async () => {
      const {follower, list, select, userScrollTo, dataChange} = await setup();
      await select('e3');
      await userScrollTo(1000);
      await dataChange({ids: [...entryIds(100).filter(id => id !== 'e3'), 'e3']}, true);
      expect(list.scrollToIndex).not.toHaveBeenCalled();
      expect(follower.showSelectedDirection).toBe('below');
    });
  });
});
