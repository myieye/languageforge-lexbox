import {expect, it} from 'vitest';
import type {IPreferencesService} from '$lib/dotnet-types/generated-types/FwLiteShared/Services';
import {StoredList} from './stored-list.svelte';

function preferences() {
  const values = new Map<string, string>();
  const service: IPreferencesService = {
    get: key => Promise.resolve(values.get(key)),
    set: (key, value) => {
      values.set(key, value);
      return Promise.resolve();
    },
    remove: key => {
      values.delete(key);
      return Promise.resolve();
    },
  };
  return {values, service};
}

it('keeps thousands of items, none in a setting that is too large for Windows', async () => {
  const {values, service} = preferences();
  const list = new StoredList('list', service);
  const items = Array.from({length: 2000}, (_, i) => `item${i}`);
  await Promise.all(items.map(item => list.add(item)));

  expect(list.items).toEqual(items);
  expect(Math.max(...[...values.values()].map(value => value.length * 2))).toBeLessThan(8 * 1024);
  const reopened = new StoredList('list', service);
  await expect.poll(() => reopened.loaded).toBe(true);
  expect(reopened.items).toEqual(items);
});

it('still finds what comes after a part that was emptied', async () => {
  const {service} = preferences();
  const list = new StoredList('list', service);
  const items = Array.from({length: 1000}, (_, i) => `item${i}`);
  for (const item of items) await list.add(item);
  await list.remove(items.slice(0, 700));
  await list.add('item999');

  const reopened = new StoredList('list', service);
  await expect.poll(() => reopened.loaded).toBe(true);
  expect(reopened.items).toEqual(items.slice(700));
});

it('keeps what another window added', async () => {
  const {service} = preferences();
  const [one, other] = [new StoredList('list', service), new StoredList('list', service)];
  await one.add('a');
  await other.add('b');
  await one.add('c');
  expect(one.items).toEqual(['a', 'b', 'c']);
  await other.remove(['a']);
  expect(other.items).toEqual(['b', 'c']);
});

it('goes on after a setting could not be written', async () => {
  const {service} = preferences();
  const list = new StoredList('list', service);
  const {set} = service;
  service.set = () => Promise.reject(new Error('full'));
  await expect(list.add('a')).rejects.toThrow('full');
  expect(list.items).toEqual([]);
  service.set = set;
  await list.add('b');
  expect(list.items).toEqual(['b']);
});
