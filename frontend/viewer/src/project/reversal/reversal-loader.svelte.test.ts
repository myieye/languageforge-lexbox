import {afterEach, beforeEach, describe, expect, it, vi} from 'vitest';
import {flushSync} from 'svelte';
import type {IReversalIndexRow} from '$lib/dotnet-types/generated-types/MiniLcm/Models/IReversalIndexRow';
import {ReversalLoader, type ReversalQuery} from './reversal-loader.svelte';

function row(id: string): IReversalIndexRow {
  return {id, text: id, words: [], subentries: []};
}

function ids(count: number, prefix = 'r'): string[] {
  return Array.from({length: count}, (_, i) => `${prefix}${i}`);
}

describe('ReversalLoader', () => {
  let stop: () => void = () => undefined;
  const query = $state<ReversalQuery>({writingSystem: 'en', search: '', matchDiacritics: false});
  let rendered: [number, number] = [0, 0];
  const api = {
    findReversalEntries: vi.fn<(ws: string, search: string, matchDiacritics: boolean) => Promise<string[]>>(),
    getReversalIndexRows: vi.fn<(ws: string, ids: string[]) => Promise<IReversalIndexRow[]>>(),
  };

  beforeEach(() => {
    vi.useFakeTimers();
    Object.assign(query, {writingSystem: 'en', search: '', matchDiacritics: false});
    rendered = [0, 0];
    api.findReversalEntries.mockReset().mockImplementation(() => Promise.resolve(ids(25)));
    api.getReversalIndexRows.mockReset().mockImplementation((_, wanted) => Promise.resolve(wanted.map(row)));
  });
  afterEach(() => {
    stop();
    vi.useRealTimers();
  });

  function create(): ReversalLoader {
    let loader!: ReversalLoader;
    stop = $effect.root(() => {
      loader = new ReversalLoader(api, () => ({...query}), () => rendered, 10);
    });
    flushSync();
    return loader;
  }
  async function settle(ms = 1000) {
    flushSync();
    await vi.advanceTimersByTimeAsync(ms);
  }

  it('loads the whole order but only the first rows', async () => {
    const loader = create();
    await settle();

    expect(loader.loading).toBe(false);
    expect(loader.results?.ids).toHaveLength(25);
    expect([...loader.results!.rows.keys()]).toEqual(ids(10));
  });

  it('loads the batch of a row once', async () => {
    const loader = create();
    await settle();
    await Promise.all([loader.loadRow(22), loader.loadRow(24)]);

    expect(loader.results?.rows.get('r24')?.text).toBe('r24');
    expect(api.getReversalIndexRows).toHaveBeenCalledTimes(2);
    expect(api.getReversalIndexRows).toHaveBeenLastCalledWith('en', ['r20', 'r21', 'r22', 'r23', 'r24']);
  });

  it('marks an entry that is gone by the time its row loads', async () => {
    const loader = create();
    await settle();
    api.getReversalIndexRows.mockResolvedValue([row('r11')]);
    await loader.loadRow(10);

    expect(loader.results?.rows.get('r10')).toBeNull();
    expect(loader.results?.rows.get('r11')).toBeTruthy();
  });

  it('waits until the index is known', async () => {
    query.writingSystem = undefined;
    const loader = create();
    await settle();
    expect(api.findReversalEntries).not.toHaveBeenCalled();

    query.writingSystem = 'es';
    await settle();
    expect(loader.results?.query.writingSystem).toBe('es');
  });

  it('ignores the late answer of an older search, and shows the previous results until then', async () => {
    const loader = create();
    await settle();
    let answerFirst!: (found: string[]) => void;
    api.findReversalEntries.mockImplementationOnce(() => new Promise(resolve => answerFirst = resolve));
    query.search = 'a';
    await settle();
    expect(loader.results?.query.search).toBe('');
    expect(loader.loading).toBe(true);

    api.findReversalEntries.mockResolvedValueOnce(['new']);
    query.search = 'ab';
    await settle();
    answerFirst(['old']);
    await settle();

    expect(loader.results?.ids).toEqual(['new']);
  });

  it('ignores an older search whose rows come late', async () => {
    const loader = create();
    await settle();
    let answerRows!: (rows: IReversalIndexRow[]) => void;
    api.findReversalEntries.mockResolvedValueOnce(['old']);
    api.getReversalIndexRows.mockImplementationOnce(() => new Promise(resolve => answerRows = resolve));
    query.search = 'a';
    await settle();
    api.findReversalEntries.mockResolvedValueOnce(['new']);
    query.search = 'ab';
    await settle();
    answerRows([row('old')]);
    await settle();

    expect(loader.results?.ids).toEqual(['new']);
  });

  it('refreshes the rows on screen after a change', async () => {
    const loader = create();
    await settle();
    rendered = [12, 14];
    api.findReversalEntries.mockResolvedValue(ids(30, 'n'));
    loader.refreshSoon();
    await settle();

    expect(loader.results?.ids).toHaveLength(30);
    expect([...loader.results!.rows.keys()]).toEqual(ids(30, 'n').slice(10, 20));
  });

  it('searches again when the data changed during a search', async () => {
    const loader = create();
    loader.refreshSoon();
    await settle(2000);

    expect(api.findReversalEntries).toHaveBeenCalledTimes(2);
  });

  it('keeps the results when a search fails, and recovers', async () => {
    const loader = create();
    await settle();
    api.findReversalEntries.mockRejectedValueOnce(new Error('no'));
    query.search = 'a';
    await settle();
    expect(loader.error?.message).toBe('no');
    expect(loader.results?.ids).toHaveLength(25);

    await loader.retry();
    expect(loader.error).toBeUndefined();
    expect(loader.results?.query.search).toBe('a');
  });

  it('loads a batch again after it failed', async () => {
    const loader = create();
    await settle();
    api.getReversalIndexRows.mockRejectedValueOnce(new Error('no'));
    await loader.loadRow(10);
    expect(loader.error?.message).toBe('no');

    await loader.loadRow(10);
    expect(loader.results?.rows.get('r10')).toBeTruthy();
  });
});
