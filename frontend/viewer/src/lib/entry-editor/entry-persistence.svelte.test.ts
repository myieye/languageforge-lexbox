import type {IEntry} from '$lib/dotnet-types';
import {flushSync} from 'svelte';
import {beforeEach, describe, expect, it, vi} from 'vitest';
import {EntryPersistence} from './entry-persistence.svelte';

type Save = {before: IEntry; after: IEntry; resolve: (entry: IEntry) => void; reject: (e: Error) => void};
const saves: Save[] = [];

vi.mock('$lib/services/service-provider', () => ({
  useMiniLcmApi: () => ({
    updateEntry: (before: IEntry, after: IEntry) => new Promise<IEntry>((resolve, reject) => saves.push({before, after, resolve, reject})),
  }),
}));
vi.mock('$lib/services/save-event-service.svelte', () => ({useSaveHandler: () => ({handleSave: <T>(save: () => T) => save()})}));

function entry(id: string, note: string): IEntry {
  return {id, note} as unknown as IEntry;
}
async function settle(): Promise<void> {
  await new Promise(resolve => setTimeout(resolve));
}

describe('EntryPersistence', () => {
  let loaded = $state.raw<IEntry>();
  let persistence: EntryPersistence;

  beforeEach(() => {
    saves.length = 0;
    loaded = entry('a', 'v0');
    const stop = $effect.root(() => { persistence = new EntryPersistence(() => loaded); });
    flushSync();
    return stop;
  });

  it('saves one after the other, each compared with the one before', async () => {
    const all = Promise.all(['v1', 'v2', 'v3'].map(note => persistence.updateEntry(entry('a', note))));
    await settle();
    expect(saves).toHaveLength(1);
    // What the backend returns can hold other people's edits. Compared with that, the next save would undo them.
    for (let i = 0; i < 3; i++) {
      saves[i].resolve(entry('a', `v${i + 1} and an edit by someone else`));
      await settle();
    }
    await all;
    expect(saves.map(s => [s.before, s.after])).toEqual([
      [entry('a', 'v0'), entry('a', 'v1')], [entry('a', 'v1'), entry('a', 'v2')], [entry('a', 'v2'), entry('a', 'v3')],
    ]);
  });

  it('sends the edits of a failed save again with the next one', async () => {
    const first = persistence.updateEntry(entry('a', 'v1'));
    const second = persistence.updateEntry(entry('a', 'v2'));
    await settle();
    saves[0].reject(new Error('failed'));
    await expect(first).rejects.toThrow('failed');
    await settle();
    expect(saves[1].before).toEqual(entry('a', 'v0'));
    saves[1].resolve(entry('a', 'v2'));
    await second;
  });

  it('compares with the reloaded entry when one arrived during the save', async () => {
    const first = persistence.updateEntry(entry('a', 'v1'));
    await settle();
    loaded = entry('a', 'reloaded');
    flushSync();
    const second = persistence.updateEntry(entry('a', 'v2'));
    saves[0].resolve(entry('a', 'v1'));
    await first;
    await settle();
    expect(saves[1].before).toEqual(entry('a', 'reloaded'));
    saves[1].resolve(entry('a', 'v2'));
    await second;
  });

  it('keeps a waiting save apart from another entry opened meanwhile', async () => {
    const first = persistence.updateEntry(entry('a', 'v1'));
    const second = persistence.updateEntry(entry('a', 'v2'));
    loaded = entry('b', 'other');
    flushSync();
    const third = persistence.updateEntry(entry('b', 'other v1'));
    await settle();
    saves[0].resolve(entry('a', 'v1'));
    await settle();
    saves[1].resolve(entry('a', 'v2'));
    await settle();
    saves[2].resolve(entry('b', 'other v1'));
    await Promise.all([first, second, third]);
    expect(saves.map(s => [s.before, s.after])).toEqual([
      [entry('a', 'v0'), entry('a', 'v1')], [entry('a', 'v1'), entry('a', 'v2')], [entry('b', 'other'), entry('b', 'other v1')],
    ]);
  });
});
