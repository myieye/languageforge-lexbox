import {type IEntry, type IMiniLcmJsInvokable, type IWritingSystem, WritingSystemType} from '$lib/dotnet-types';
import {defaultEntry, defaultSense} from '$lib/utils';
import {expect, it} from 'vitest';
import {subjectsFrom} from './round-total';
import {TasksService} from './tasks-service';

const english = {wsId: 'en', abbreviation: 'Eng', type: WritingSystemType.Analysis} as IWritingSystem;
const task = [...TasksService.makeSenseTasks([english])].find(t => t.id === 'sense-no-gloss-en')!;

function entryWith(missing: number, filled = 0): IEntry {
  const entry = defaultEntry();
  entry.senses = [
    ...Array.from({length: missing}, () => defaultSense(entry.id)),
    ...Array.from({length: filled}, () => ({...defaultSense(entry.id), gloss: {en: 'word'}})),
  ];
  return entry;
}

function count(list: IEntry[], first: IEntry, max = 10) {
  const api = {
    getEntryIndex: (id: string) => Promise.resolve(list.findIndex(e => e.id === id)),
    getEntries: ({offset, count}: {offset: number, count: number}) => Promise.resolve(list.slice(offset, offset + count)),
  } as unknown as IMiniLcmJsInvokable;
  return subjectsFrom(api, task, first, max);
}

it('counts the senses to fill in, not the entries', async () => {
  const list = [entryWith(3), entryWith(1, 2)];
  expect(await count(list, list[0])).toBe(4);
});

it('starts at the opened entry, since Next only goes down the list', async () => {
  const list = [entryWith(3), entryWith(2), entryWith(1)];
  expect(await count(list, list[1])).toBe(3);
});

it('stops at the size of a round', async () => {
  const long = Array.from({length: 30}, () => entryWith(1));
  expect(await count(long, long[0])).toBe(10);
  const manySenses = [entryWith(25)];
  expect(await count(manySenses, manySenses[0])).toBe(10);
  expect(await count(long, long[0], 4)).toBe(4);
});

it('starts at the top when a sync just took the opened entry out of the list', async () => {
  const list = [entryWith(1), entryWith(1)];
  expect(await count(list, entryWith(1))).toBe(2);
});
