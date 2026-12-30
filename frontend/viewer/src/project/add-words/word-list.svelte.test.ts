import {MorphTypeKind, type IEntry, type IEntryOutline, type IMiniLcmJsInvokable} from '$lib/dotnet-types';
import type {IPreferencesService} from '$lib/dotnet-types/generated-types/FwLiteShared/Services';
import {SaveHandler} from '$lib/services/save-event-service.svelte';
import {StoredWordList} from '$lib/storage/stored-word-list';
import {beforeEach, expect, it, vi} from 'vitest';
import {AddedWords} from './added-words.svelte';
import type {StoredWord, WordStore} from './word-store';
import {WordList} from './word-list.svelte';

let entries: Map<string, IEntry>;
let values: Map<string, string>;
let stored: Map<string, StoredWord>;
let failing: string | undefined;
let reads: string[];

function call<T>(name: string, action: () => T): Promise<T> {
  reads.push(name);
  return failing === name ? Promise.reject(new Error('refused')) : Promise.resolve(action());
}

const api = {
  getEntry: (id: string) => call('getEntry', () => structuredClone(entries.get(id))),
  createEntry: (entry: IEntry) => call('createEntry', () => void entries.set(entry.id, structuredClone(entry))),
  updateEntry: (_: IEntry, after: IEntry) => call('updateEntry', () => void entries.set(after.id, structuredClone(after))),
  deleteEntry: (id: string) => call('deleteEntry', () => void entries.delete(id)),
  countEntries: () => call('countEntries', () => entries.size),
  getEntryOutlines: (offset: number, count: number) => call('getEntryOutlines', () =>
    [...entries.values()].sort((a, b) => a.id < b.id ? -1 : 1).slice(offset, offset + count)),
  getEntriesByIds: (ids: string[]) => call('getEntriesByIds', () => ids.map(id => entries.get(id)).filter(entry => !!entry)),
  saveFile: (_: Blob, {filename}: {filename: string}) => call('saveFile', () => ({result: 'SavedLocally', mediaUri: filename})),
} as unknown as IMiniLcmJsInvokable;

const preferences: IPreferencesService = {
  get: key => Promise.resolve(values.get(key)),
  set: (key, value) => Promise.resolve(void values.set(key, value)),
  remove: key => Promise.resolve(void values.delete(key)),
};

const store: WordStore = {
  all: () => Promise.resolve([...stored.values()]),
  put: word => Promise.resolve(void stored.set(word.id, {...word})),
  delete: id => Promise.resolve(void stored.delete(id)),
};

function open() {
  let words!: AddedWords;
  let list!: WordList;
  $effect.root(() => {
    words = new AddedWords({
      api: () => api,
      project: 'crdt:demo',
      languages: () => ({word: 'seh', gloss: 'en', recording: 'seh-Zxxx-x-audio'}),
      languagesReady: () => Promise.resolve(),
      store,
      saveHandler: new SaveHandler(),
      toFlac: file => Promise.resolve(file),
    });
    list = new WordList(() => api, words, new StoredWordList('list', preferences));
  });
  return {words, list};
}

async function start(prompts: string[], language = 'en') {
  const opened = open();
  await opened.list.visit();
  await opened.list.replace({prompts, language});
  return opened;
}

function has(gloss: string, id = `old-${gloss}`, language = 'en') {
  entries.set(id, {id, lexemeForm: {seh: 'zz'}, citationForm: {}, morphType: MorphTypeKind.Stem,
    senses: [{id: `sense-${id}`, gloss: {[language]: gloss}}]} as unknown as IEntry & IEntryOutline);
}

const at = (list: WordList) => list.prompts[list.index];
const type = (words: AddedWords, word: string) => words.addText(words.prompt, word);
function say(words: AddedWords) {
  const recording = words.beginRecording('audio/webm');
  recording.add(new Blob(['sound']));
  return recording.end(2000)!;
}
const settled = (words: AddedWords) => vi.waitFor(() => expect(words.words.every(({running}) => !running)).toBe(true));
const saved = () => [...entries.values()].filter(({id}) => !id.startsWith('old'))
  .map(({lexemeForm, senses}) => [lexemeForm.seh, senses.map(({gloss}) => gloss)]);

beforeEach(() => {
  entries = new Map();
  values = new Map();
  stored = new Map();
  failing = undefined;
  reads = [];
  URL.createObjectURL = () => 'blob:word';
});

it('gives each word the meaning it was asked for, in the language of the list', async () => {
  const {words, list} = await start(['eau', 'lune'], 'fr');
  type(words, 'madzi');
  list.next();
  say(words);
  await settled(words);
  expect(saved()).toEqual([['madzi', [{fr: 'eau'}]], [undefined, [{fr: 'lune'}]]]);
});

it('takes several words for one prompt, and a sound for the last of them', async () => {
  const {words, list} = await start(['water', 'moon']);
  type(words, 'a');
  type(words, 'b');
  say(words);
  await settled(words);
  expect(entries.size).toBe(2);
  expect(saved()).toEqual([['a', [{en: 'water'}]], ['b', [{en: 'water'}]]]);
  expect(at(list)).toBe('water');
});

it('gives a sound to no word of another prompt', async () => {
  const {words, list} = await start(['water', 'moon']);
  failing = 'createEntry';
  const failed = type(words, 'a');
  await settled(words);
  failing = undefined;
  list.next();
  expect(list.shows(failed)).toBe(true); // it needs attention
  words.current = failed;
  expect(words.waitsForText).toBe(false);
  expect(say(words)).not.toBe(failed);
  words.retry(failed);
  await settled(words);
  expect(list.shows(failed)).toBe(false);
  expect(saved()).toHaveLength(2);
  expect(saved()).toEqual(expect.arrayContaining([['a', [{en: 'water'}]], [undefined, [{en: 'moon'}]]]));
});

it('adds a word that comes late to its own prompt, and it gets nothing from the next one', async () => {
  const {words, list} = await start(['water', 'moon']);
  const {prompt} = words;
  list.next();
  words.addText(prompt, 'a');
  expect(words.current).toBeUndefined();
  say(words);
  await settled(words);
  expect(saved()).toEqual(expect.arrayContaining([['a', [{en: 'water'}]], [undefined, [{en: 'moon'}]]]));
});

it('keeps the meaning of a recording when the app is killed', async () => {
  const {words} = await start(['water', 'moon']);
  words.beginRecording('audio/webm').add(new Blob(['sound']));
  await vi.waitFor(() => expect(stored.size).toBe(1));
  const next = open();
  await next.words.start();
  await settled(next.words);
  expect(saved()).toEqual([[undefined, [{en: 'water'}]]]);
});

it('passes over what has a word already, and shows it on the way back', async () => {
  has('Water');
  has('moon', 'old-moon', 'fr'); // another language says nothing
  has('sun');
  const {list} = await start(['water', 'moon', 'sun', 'star']);
  expect(at(list)).toBe('moon');
  expect(list.existing).toEqual([]);
  expect(list.unanswered).toBe(2);
  list.next();
  expect(at(list)).toBe('star');
  list.back();
  expect(list.existing.map(({id}) => id)).toEqual(['old-sun']);
  expect(list.answered).toBe(true);
});

it('comes back to skipped prompts from the end', async () => {
  const {words, list} = await start(['water', 'moon', 'sun']);
  list.next();
  type(words, 'mwezi');
  list.next();
  type(words, 'dzuwa');
  list.next();
  expect(list.atEnd).toBe(true);
  expect(words.prompt).toBeUndefined();
  expect(list.unanswered).toBe(1);
  list.startAgain();
  expect(at(list)).toBe('water');
  list.next();
  list.back();
  expect(at(list)).toBe('sun');
});

it('asks again when the word is removed or deleted', async () => {
  const {words, list} = await start(['water', 'moon']);
  const word = type(words, 'a');
  await settled(words);
  list.entriesChanged([word.id]);
  await list.visit(); // it has read the change
  expect(list.answered).toBe(true);
  words.remove(word);
  expect(list.answered).toBe(false);
  expect(list.existing).toEqual([]);
  words.putBack();
  expect(list.answered).toBe(true);
  words.remove(word);
  list.next(); // from here on it is really gone
  await vi.waitFor(() => expect(entries.size).toBe(0));
  list.entriesChanged([word.id]);
  await vi.waitFor(() => expect(list.unanswered).toBe(2));
});

it('hears of words that others add', async () => {
  const {list} = await start(['water', 'moon', 'sun']);
  has('moon');
  list.entriesChanged(['old-moon']);
  await vi.waitFor(() => expect(list.unanswered).toBe(2));
  list.next();
  expect(at(list)).toBe('sun');
  expect(reads.filter(name => name === 'getEntryOutlines')).toHaveLength(1);
});

it('reads the dictionary again after it was closed meanwhile', async () => {
  const {list} = await start(['water', 'moon', 'sun']);
  list.leave();
  has('moon');
  list.entriesChanged(['old-moon']);
  expect(reads.filter(name => name === 'getEntriesByIds')).toHaveLength(0);
  await list.visit();
  expect(list.unanswered).toBe(2);
});

it('goes on tomorrow where it was, with the same words found', async () => {
  const first = await start(['water', 'moon', 'sun']);
  first.list.next();
  type(first.words, 'mwezi');
  await settled(first.words);
  const {words, list} = open();
  await list.visit();
  expect(at(list)).toBe('moon');
  expect(words.prompt).toEqual({gloss: 'moon', language: 'en'});
  expect(list.existing).toHaveLength(1);
});

it('closes, and goes on later at the same place', async () => {
  const {words, list} = await start(['water', 'moon']);
  words.topic = {id: 'topic', code: '1', name: {}, predefined: true} as never;
  list.next();
  expect(type(words, 'mwezi').topic).toBeUndefined();
  list.close();
  expect(words.prompt).toBeUndefined();
  const {data} = type(words, 'nyumba');
  expect(data.gloss).toBeUndefined();
  expect(data.topic?.code).toBe('1');
  const next = open();
  await next.list.visit();
  expect(next.list.open).toBe(false);
  expect(next.words.prompt).toBeUndefined();
  next.list.resume();
  expect(at(next.list)).toBe('moon');
});

it('works without knowing what the dictionary has', async () => {
  vi.spyOn(console, 'error').mockImplementation(() => undefined);
  has('moon');
  failing = 'getEntryOutlines';
  const {words, list} = await start(['water', 'moon']);
  type(words, 'a');
  list.next();
  expect(at(list)).toBe('moon'); // shown rather than passed over
  await settled(words);
  expect(saved()).toEqual([['a', [{en: 'water'}]]]);
  failing = undefined;
  list.leave();
  await list.visit();
  expect(list.existing).toHaveLength(1);
});

it('forgets no change that could not be read', async () => {
  vi.spyOn(console, 'error').mockImplementation(() => undefined);
  const {list} = await start(['water', 'moon']);
  has('moon');
  failing = 'getEntriesByIds';
  list.entriesChanged(['old-moon']);
  await list.visit();
  expect(list.unanswered).toBe(2);
  failing = undefined;
  await list.visit();
  expect(list.unanswered).toBe(1);
});

it('is quick with 10,000 prompts and 20,000 words', async () => {
  for (let i = 0; i < 20_000; i++) has(`meaning ${i}`);
  const {list} = await start(Array.from({length: 10_000}, (_, i) => `meaning ${i + 15_000}`));
  expect(list.unanswered).toBe(5000);
  const begin = performance.now();
  for (let i = 0; i < 20; i++) list.next();
  expect((performance.now() - begin) / 20).toBeLessThan(100);
});
