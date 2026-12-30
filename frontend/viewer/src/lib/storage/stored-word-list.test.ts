import type {IPreferencesService} from '$lib/dotnet-types/generated-types/FwLiteShared/Services';
import {beforeEach, expect, it} from 'vitest';
import {StoredWordList} from './stored-word-list';

let values: Map<string, string>;
let setsUntilFull: number;

const service = {
  get: key => Promise.resolve(values.get(key)),
  set: (key, value) => {
    if (!setsUntilFull--) return Promise.reject(new Error('full'));
    values.set(key, value);
    return Promise.resolve();
  },
  remove: key => Promise.resolve(void values.delete(key)),
} satisfies IPreferencesService;
const open = () => new StoredWordList('list', service);

beforeEach(() => {
  values = new Map();
  setsUntilFull = Infinity;
});

it('keeps thousands of prompts, in settings that Windows can hold', async () => {
  const prompts = Array.from({length: 5000}, (_, i) => `${i % 2 ? 'a' : ''}${'👩'.repeat(20)} ${i}`);
  const stored = open();
  await stored.replace({language: 'en', prompts});
  await stored.setPlace({index: 4321, open: true});
  expect(await open().load()).toEqual({language: 'en', prompts, index: 4321, open: true});
  for (const value of values.values()) {
    expect(value.length * 2).toBeLessThan(8000);
    expect(value.isWellFormed()).toBe(true);
  }
});

it('has nothing at first', async () => {
  expect(await open().load()).toBeUndefined();
});

it('begins a new list at its start, and leaves nothing of the old one', async () => {
  const stored = open();
  await stored.replace({language: 'en', prompts: Array.from({length: 1000}, (_, i) => `meaning ${i}`)});
  await stored.setPlace({index: 7, open: true});
  await stored.replace({language: 'fr', prompts: ['eau']});
  expect(await open().load()).toEqual({language: 'fr', prompts: ['eau'], index: 0, open: false});
  expect(values.size).toBe(2);
});

it('keeps the old list when there is no room for the new one', async () => {
  const stored = open();
  await stored.replace({language: 'en', prompts: ['water']});
  await stored.setPlace({index: 1, open: true});
  const before = new Map(values);
  setsUntilFull = 2;
  await expect(stored.replace({language: 'fr', prompts: Array.from({length: 1000}, (_, i) => `sens ${i}`)})).rejects.toThrow('full');
  expect(values).toEqual(before);
  setsUntilFull = Infinity;
  await stored.setPlace({index: 0, open: true});
  expect(await open().load()).toEqual({language: 'en', prompts: ['water'], index: 0, open: true});
});

it('keeps the place in a new list while another window goes through the old one', async () => {
  const first = open();
  await first.replace({language: 'en', prompts: ['water', 'moon']});
  const second = open();
  await second.load();
  await second.replace({language: 'fr', prompts: ['eau', 'lune', 'soleil']});
  await second.setPlace({index: 2, open: true});
  await first.setPlace({index: 1, open: true});
  expect(await open().load()).toEqual({language: 'fr', prompts: ['eau', 'lune', 'soleil'], index: 2, open: true});
});

it('removes the list of another window when it is replaced', async () => {
  const first = open();
  await first.replace({language: 'en', prompts: ['water']});
  await open().replace({language: 'fr', prompts: ['eau']});
  await first.replace({language: 'pt', prompts: ['lua']});
  expect(values.size).toBe(2);
  expect(await open().load()).toMatchObject({language: 'pt', prompts: ['lua']});
});
