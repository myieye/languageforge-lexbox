import {flushSync} from 'svelte';
import {describe, expect, it, vi} from 'vitest';
import {MorphTypeKind, type IEntry, type IEntryOutline, type IWritingSystem} from '$lib/dotnet-types';
import {StoredList} from '$lib/storage/stored-list.svelte';
import {DuplicatesService} from './duplicates-service.svelte';

const word = (id: string, form: string): IEntryOutline => ({id, lexemeForm: {v: form}, citationForm: {}, morphType: MorphTypeKind.Stem, senses: []});

const noDecisions = {items: [], loaded: true} as unknown as StoredList;

function setup(words: IEntryOutline[], decisions = noDecisions) {
  const stored = new Map(words.map(outline => [outline.id, outline]));
  const api = {
    countEntries: vi.fn(() => Promise.resolve(stored.size)),
    getEntryOutlines: vi.fn((offset: number, count: number) => Promise.resolve([...stored.values()].slice(offset, offset + count))),
    getEntriesByIds: vi.fn((ids: string[]) => Promise.resolve(ids.flatMap(id => stored.get(id) ?? []) as unknown as IEntry[])),
  };
  const writingSystems = {
    vernacularNoAudio: [{wsId: 'v'} as IWritingSystem], analysisNoAudio: [{wsId: 'en'} as IWritingSystem], headword: (entry: Pick<IEntryOutline, 'lexemeForm'>, wsId = 'v') => entry.lexemeForm[wsId] ?? '',
  };
  const service = new DuplicatesService(() => api, writingSystems, decisions);
  const sets = () => service.sets?.map(set => set.ids.join());
  return {stored, api, service, sets, writingSystems};
}

describe('the list of possible duplicates', () => {
  it('reads page by page and tells how far it is', async () => {
    const {service, api, sets} = setup(Array.from({length: 4500}, (_, i) => word(`${i}`.padStart(4, '0'), `w${i % 4499}`)));
    const progress: unknown[] = [];
    const read = api.getEntryOutlines.getMockImplementation()!;
    api.getEntryOutlines.mockImplementation((offset, count) => {
      progress.push(service.progress);
      return read(offset, count);
    });
    await service.open();
    expect(progress).toEqual([{done: 0, total: 4500}, {done: 2000, total: 4500}, {done: 4000, total: 4500}]);
    expect(service.progress).toBeUndefined();
    expect(sets()).toEqual(['0000,4499']);
  });

  it('reads only what changed when it opens again', async () => {
    const {service, api, sets, stored} = setup([word('1', 'a'), word('2', 'a'), word('3', 'b')]);
    await service.open();
    service.close();
    stored.set('3', word('3', 'a'));
    service.entriesChanged(['3']);
    expect(api.getEntriesByIds).not.toHaveBeenCalled();
    await service.open();
    await expect.poll(sets).toEqual(['1,2,3']);
    expect(api.getEntryOutlines).toHaveBeenCalledTimes(1);
    expect(api.getEntriesByIds.mock.calls).toEqual([[['3']]]);
  });

  it('notices a change that was never announced when the number of words differs', async () => {
    const {service, sets, stored} = setup([word('1', 'a'), word('2', 'a')]);
    await service.open();
    stored.delete('2');
    await service.open();
    await expect.poll(sets).toEqual([]);
  });

  it('knows about a merge that it was not told about yet', async () => {
    const {service, sets, stored} = setup([word('1', 'a'), word('2', 'a'), word('3', 'a')]);
    await service.open();
    service.lastOpened = {set: service.sets![0], index: 0};
    stored.delete('1');
    // As many words as before
    stored.set('4', word('4', 'b'));
    const {marks} = service.lastOpened.set;
    // Right away, before everything is compared again, and still the same set after that
    await service.open();
    expect(sets()).toEqual(['2,3']);
    expect(service.sets![0].marks).toEqual(marks.slice(1));
    const [before] = service.sets!;
    service.entriesChanged(['4']);
    await expect.poll(() => service.sets).not.toContain(before);
    expect(service.sets).toEqual([before]);
  });

  it('does not miss a change that arrives while it reads', async () => {
    const {service, api, sets, stored} = setup([word('1', 'a'), word('2', 'b')]);
    const read = api.getEntryOutlines.getMockImplementation()!;
    api.getEntryOutlines.mockImplementationOnce(async (offset, count) => {
      const page = await read(offset, count);
      stored.set('2', word('2', 'a'));
      service.entriesChanged(['2']);
      return page;
    });
    await service.open();
    expect(sets()).toEqual(['1,2']);
  });

  it.each([1, 400, 2500])('misses no word when %i others are deleted between two pages', async (deleted) => {
    const id = (i: number) => `${i}`.padStart(4, '0');
    const {service, api, sets, stored} = setup(Array.from({length: 6000}, (_, i) => word(id(i), i === 2000 || i === 5999 ? 'same' : `w${i}`)));
    const read = api.getEntryOutlines.getMockImplementation()!;
    api.getEntryOutlines.mockImplementationOnce(async (offset, count) => {
      const page = await read(offset, count);
      const gone = [...stored.keys()].filter(key => key !== '2000' && key !== '5999').slice(0, deleted);
      gone.forEach(key => stored.delete(key));
      service.entriesChanged(gone);
      return page;
    });
    await service.open();
    expect(sets()).toEqual(['2000,5999']);
  });

  it('tries again after an error, with nothing forgotten', async () => {
    const {service, api, sets, stored} = setup([word('1', 'a'), word('2', 'b')]);
    api.getEntryOutlines.mockRejectedValueOnce(new Error('offline'));
    await expect(service.open()).rejects.toThrow('offline');
    expect(service.progress).toBeUndefined();
    await service.open();
    expect(sets()).toEqual([]);

    service.close();
    stored.set('2', word('2', 'a'));
    service.entriesChanged(['2']);
    api.getEntriesByIds.mockRejectedValueOnce(new Error('offline'));
    await expect(service.open()).rejects.toThrow('offline');
    await service.open();
    flushSync();
    await expect.poll(sets).toEqual(['1,2']);
  });

  it('leaves the rest of a set where the user looks at it, also when nothing else speaks for it', async () => {
    const river = (id: string, form: string, gloss: string) => ({...word(id, form), senses: [{gloss: {en: gloss}}]}) as IEntryOutline;
    const {service, sets, stored} = setup([river('1', 'a', 'river'), river('2', 'a', 'river'), river('3', 'a', 'arm'), river('4', 'b', 'x'), river('5', 'b', 'x'), river('6', 'c', 'x')]);
    await service.open();
    expect(sets()).toEqual(['1,2,3', '4,5']);
    service.lastOpened = {set: service.sets![0], index: 0};
    stored.delete('1');
    await service.open();
    const [before] = service.sets!;
    stored.set('6', river('6', 'b', 'x'));
    service.entriesChanged(['6']);
    await expect.poll(sets).toEqual(['2,3', '4,5,6']);
    expect(service.sets![0]).toEqual(before);
  });

  it('compares nothing again when the user cancels a merge', async () => {
    const {service} = setup([word('1', 'a'), word('2', 'a')]);
    await service.open();
    const {sets} = service;
    service.close();
    service.lastOpened = {set: sets![0], index: 0};
    await service.open();
    await new Promise(resolve => setTimeout(resolve, 100));
    expect(service.sets).toBe(sets);
  });

  it('never brings back a merged word, when it was still comparing as the user came back', async () => {
    const {service, api, stored} = setup(Array.from({length: 6000}, (_, i) => word(`${i}`, `w${i % 3000}`)));
    await service.open();
    const has = (id: string) => service.sets!.some(set => set.ids.includes(id));
    stored.set('8', word('8', 'w1'));
    service.entriesChanged(['8']);
    await expect.poll(() => api.getEntriesByIds.mock.calls.length, {interval: 1}).toBe(1);
    expect(has('7')).toBe(true);

    service.lastOpened = {set: service.sets!.find(set => set.ids.includes('7'))!, index: 0};
    stored.delete('7');
    await service.open();
    expect(service.sets!.some(({ids}) => ids.includes('8') && ids.includes('1'))).toBe(false);
    let broughtBack = false;
    await expect.poll(() => {
      broughtBack ||= has('7');
      return service.sets!.some(({ids}) => ids.includes('8') && ids.includes('1'));
    }, {interval: 1, timeout: 5000}).toBe(true);
    expect(broughtBack || has('7')).toBe(false);
  });

  function storedDecisions() {
    const values = new Map<string, string>();
    return new StoredList('decisions', {
      get: key => Promise.resolve(values.get(key)),
      set: (key, value) => Promise.resolve(void values.set(key, value)),
      remove: key => Promise.resolve(void values.delete(key)),
    });
  }

  it('keeps a decision for one half of a set that fell apart when the other half gets another one', async () => {
    const river = (id: string, form: string) => ({...word(id, form), senses: [{gloss: {en: 'river'}}]}) as IEntryOutline;
    const {service, sets, stored} = setup([river('1', 'talimo'), river('2', 'talimu'), river('3', 'talibu'), river('4', 'tasibu'), river('5', 'rasibu')], storedDecisions());
    await service.open();
    expect(sets()).toEqual(['1,2,3,4,5']);
    await service.decide(service.sets![0], 'different');
    stored.delete('3');
    service.entriesChanged(['3']);
    await expect.poll(sets).toEqual(['1,2', '4,5']);
    const [one, other] = service.sets!;
    await service.decide(one, 'check');
    expect([one, other].map(set => service.statusOf(set))).toEqual(['check', 'different']);
  });

  it('keeps one decision about a set, the last one', async () => {
    const decisions = storedDecisions();
    const {service} = setup([word('1', 'a'), word('2', 'a'), word('3', 'b'), word('4', 'b')], decisions);
    await service.open();
    const [set, other] = service.sets!;
    await service.decide(other, 'later');
    for (const status of ['later', 'different', 'later', 'different', 'check'] as const) {
      await service.decide(set, status);
      expect(service.statusOf(set)).toBe(status);
      expect(service.statusOf(other)).toBe('later');
      expect(decisions.items).toHaveLength(status === 'check' ? 1 : 2);
    }
  });

  it('compares again when the writing systems change', async () => {
    const {service, sets, writingSystems} = setup([word('1', 'a'), word('2', 'a')]);
    await service.open();
    writingSystems.vernacularNoAudio = [{wsId: 'other'} as IWritingSystem];
    await service.compareAgain();
    expect(sets()).toEqual([]);
  });
});
