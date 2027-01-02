import {MorphTypeKind, type IEntry, type IEntryOutline, type IMiniLcmJsInvokable} from '$lib/dotnet-types';
import type {IPreferencesService} from '$lib/dotnet-types/generated-types/FwLiteShared/Services';
import {SaveHandler} from '$lib/services/save-event-service.svelte';
import {StoredWordList} from '$lib/storage/stored-word-list';
import {flushSync} from 'svelte';
import {beforeEach, describe, expect, it, vi} from 'vitest';
import {AddedWords, WordsByUser} from './added-words.svelte';
import {isSaved, type StoredWord, type WordStore} from './word-store';
import {WordList} from './word-list.svelte';

let entries: Map<string, IEntry>;
let values: Map<string, string>;
let stored: Map<string, StoredWord>;
let failing: string | undefined;
let reads: string[];
let user = $state<string>();

function call<T>(name: string, action: () => T): Promise<T> {
  reads.push(name);
  return failing === name ? Promise.reject(new Error('refused')) : Promise.resolve(action());
}

const api = {
  getEntry: (id: string) => call('getEntry', () => structuredClone(entries.get(id))),
  createEntry: (entry: IEntry) => call('createEntry', () => void entries.set(entry.id, structuredClone(entry))),
  updateEntryIfUnchanged: (_: IEntry, after: IEntry) => call('updateEntry', () => (entries.set(after.id, structuredClone(after)), after)),
  deleteEntryIfUnchanged: ({id}: IEntry) => call('deleteEntry', () => entries.delete(id)),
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

/** What the dictionary has with a typed text */
let find: () => Promise<IEntry[]>;

function open() {
  let page!: WordsByUser;
  let list!: WordList;
  $effect.root(() => {
    page = new WordsByUser(() => new AddedWords({
      api: () => api,
      find: () => find(),
      project: 'crdt:demo',
      user: () => user,
      languages: () => ({word: 'seh', gloss: 'en', recording: 'seh-Zxxx-x-audio'}),
      languagesReady: () => Promise.resolve(),
      store,
      saveHandler: new SaveHandler(),
      toFlac: file => Promise.resolve(file),
    }));
    list = new WordList(() => api, () => page.current, new StoredWordList('list', preferences));
  });
  return {words: page.current, list};
}

async function start(prompts: string[], language = 'en') {
  const opened = open();
  await opened.list.visit();
  await opened.list.replace({prompts, language});
  return opened;
}

function has(gloss: string, id = `old-${gloss}`, language = 'en', lexemeForm: Record<string, string> = {seh: 'zz'}) {
  entries.set(id, {id, lexemeForm, citationForm: {}, morphType: MorphTypeKind.Stem,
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
  user = undefined;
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

it('gives a photo the meaning that was there when the camera was opened', async () => {
  const {words, list} = await start(['water', 'moon']);
  const {prompt} = words;
  list.next();
  words.addPhoto(new File(['photo'], 'photo.jpg', {type: 'image/jpeg'}), prompt);
  expect(words.current).toBeUndefined();
  await settled(words);
  expect(saved()).toEqual([[undefined, [{en: 'water'}]]]);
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

it('tells apart what the list writes in upper and in lower case', async () => {
  has('Arm');
  const {words, list} = await start(['arm', 'Arm', 'moon'], 'en');
  expect(at(list)).toBe('arm');
  expect(list.existing).toEqual([]);
  list.next();
  expect(at(list)).toBe('moon');
  list.startAgain();
  type(words, 'wosauka');
  expect(list.unanswered).toBe(1);
});

it('asks again for a meaning that has only a photo', async () => {
  has('water', 'old-water', 'en', {});
  const {words, list} = await start(['water', 'moon']);
  expect(at(list)).toBe('water');
  expect(list.existing).toHaveLength(1);
  list.next();
  const word = words.addPhoto(new File(['photo'], 'photo.jpg', {type: 'image/jpeg'}), words.prompt);
  expect(list.answered).toBe(false);
  expect(list.unanswered).toBe(2);
  say(words);
  expect(words.current).toBe(word);
  expect(list.answered).toBe(true);
  await settled(words);
});

describe('a photo of an earlier visit waits for its word', () => {
  const photo = () => new File(['photo'], 'photo.jpg', {type: 'image/jpeg'});
  const inDictionary = () => [...entries.values()]
    .map(({lexemeForm, senses}) => [Object.keys(lexemeForm).join(), senses.map(({gloss, pictures}) => `${gloss.en} ${pictures?.length ?? 0}`).join()]);

  async function photoTaken() {
    const {words, list} = await start(['water', 'moon']);
    const {id} = words.addPhoto(photo(), words.prompt);
    await settled(words);
    list.next();
    return {id, words, list};
  }

  async function restart() {
    const next = open();
    await Promise.all([next.words.start(), next.list.visit()]);
    await settled(next.words);
    return next;
  }

  it.each(['say', 'type'])('and becomes one word with it: %s', async (how) => {
    const {id} = await photoTaken();
    const {words, list} = await restart();
    expect(words.current).toBeUndefined(); // it is the turn of the moon
    list.next();
    list.startAgain();
    expect(at(list)).toBe('water');
    expect(words.current).toMatchObject({id, photoUrl: 'blob:word'});
    expect(list.existing).toEqual([]);
    if (how === 'say') say(words);
    else type(words, 'madzi');
    await settled(words);
    expect(inDictionary()).toEqual([[how === 'say' ? 'seh-Zxxx-x-audio' : 'seh', 'water 1']]);
    expect(stored.size).toBe(0);
    list.next();
    list.back();
    expect(words.current).toBeUndefined();
  });

  it('also when the app opens at its line', async () => {
    const {list} = await photoTaken();
    list.back();
    const {words} = await restart();
    say(words);
    await settled(words);
    expect(inDictionary()).toEqual([['seh-Zxxx-x-audio', 'water 1']]);
  });

  it('also without closing the app', async () => {
    const {id, words, list} = await photoTaken();
    list.back();
    expect(words.current?.id).toBe(id);
  });

  it('also without a connection', async () => {
    const {id} = await photoTaken();
    failing = 'getEntry';
    const {words, list} = await restart();
    list.back();
    await Promise.resolve();
    expect(words.current).toMatchObject({id, status: 'saved'});
    failing = undefined;
    say(words);
    await settled(words);
    expect(inDictionary()).toEqual([['seh-Zxxx-x-audio', 'water 1']]);
  });

  it.each<[string, (id: string) => void]>([
    ['wrote its word', id => (entries.get(id)!.lexemeForm.seh = 'theirs')],
    ['wrote the word as it is displayed', id => (entries.get(id)!.citationForm.seh = 'theirs')],
    ['recorded it', id => (entries.get(id)!.lexemeForm['seh-Zxxx-x-audio'] = 'theirs')],
    ['changed its meaning', id => (entries.get(id)!.senses[0].gloss.en = 'river')],
    ['took the photo out', id => (entries.get(id)!.senses[0].pictures = [])],
    ['deleted it', id => entries.delete(id)],
  ])('but not when somebody %s meanwhile', async (what, change) => {
    const {id, words: first} = await photoTaken();
    change(id);
    const theirs = structuredClone(entries.get(id));
    for (const {words, list} of [{words: first, list: undefined}, await restart()]) {
      if (list) list.back();
      else words.ask({gloss: 'water', language: 'en'});
      await vi.waitFor(() => expect(words.current).toBeUndefined());
      expect(words.words).toEqual([]);
      if (list && /word|recorded/.test(what)) expect(list.answered).toBe(true);
    }
    await vi.waitFor(() => expect(stored.size).toBe(0));
    const {words, list} = await restart();
    if (list.index) list.back();
    say(words);
    await settled(words);
    expect(entries.get(id)).toEqual(theirs);
    expect(entries.size).toBe(theirs ? 2 : 1);
  });

  it('the recording stays when it ends before the answer that the word is gone', async () => {
    const {id, words, list} = await photoTaken();
    let answer!: () => void;
    const {getEntry} = api;
    api.getEntry = (id) => new Promise(resolve => (answer = () => { api.getEntry = getEntry; resolve(getEntry(id)); }));
    list.back();
    entries.delete(id);
    const word = say(words);
    answer();
    await settled(words);
    expect(words.current).toBe(word);
    expect(inDictionary()).toEqual([['seh-Zxxx-x-audio', 'water 1']]);
  });

  it('leaves nothing on the device when the word is found deleted by trying again', async () => {
    const {id, words, list} = await photoTaken();
    entries.delete(id);
    list.back();
    words.retry(words.current!);
    await vi.waitFor(() => expect(words.words).toEqual([]));
    await words.stored;
    expect(stored.size).toBe(0);
  });

  it('but not when it is somebody else’s photo', async () => {
    has('water', 'old-water', 'en', {});
    const {words, list} = await start(['water', 'moon']);
    list.back();
    expect(words.current).toBeUndefined();
    say(words);
    await settled(words);
    expect(entries.size).toBe(2);
  });

  it('goes with the bin, and comes back from it', async () => {
    await photoTaken();
    const {words, list} = await restart();
    list.back();
    words.remove(words.current!);
    expect(words.current).toBeUndefined();
    words.putBack();
    await settled(words);
    expect([...stored.values()].map(({removed}) => removed)).toEqual([undefined]);
    words.remove(words.current!);
    list.next();
    await vi.waitFor(() => expect(entries.size + stored.size).toBe(0));
  });

  it('a second photo for the same meaning is another word', async () => {
    const {words, list} = await photoTaken();
    list.back();
    words.addPhoto(photo(), words.prompt);
    await settled(words);
    expect(inDictionary()).toEqual([['', 'water 1'], ['', 'water 1']]);
  });

  it('but not for the word of somebody else who signed in meanwhile, also on the same page', async () => {
    user = 'one';
    const {id, words, list} = await photoTaken();
    list.back();
    expect(words.current?.id).toBe(id);
    user = 'two';
    flushSync();
    await list.visit();
    expect(list.words).not.toBe(words);
    expect(list.words.words).toEqual([]);
    const word = say(list.words);
    expect(word.id).not.toBe(id);
    list.next();
    list.words.remove(word);
    list.back();
    expect(list.words.current).toBeUndefined();
    await vi.waitFor(() => expect(entries.size).toBe(1));
  });

  it('but not when it is only there because taking it off failed', async () => {
    vi.spyOn(console, 'error').mockImplementation(() => undefined);
    const {words, list} = await photoTaken();
    list.back();
    words.remove(words.current!);
    failing = 'deleteEntry';
    list.next();
    await vi.waitFor(() => expect(words.words).toMatchObject([{removalFailed: true}]));
    list.back();
    expect(words.current).toBeUndefined();
    failing = undefined;
    words.retryAll();
    await vi.waitFor(() => expect(entries.size + stored.size).toBe(0));
  });

  it('is not what is only on this device', async () => {
    const {words, list} = await photoTaken();
    expect([...stored.values()].map(isSaved)).toEqual([true]);
    list.back();
    failing = 'updateEntry';
    say(words);
    await settled(words);
    expect([...stored.values()].map(isSaved)).toEqual([false]);
  });
});

it('gives no meaning to a word that was typed before the list was opened', async () => {
  const {words, list} = await start(['water', 'moon']);
  list.close();
  const {prompt} = words;
  let answer!: (found: IEntry[]) => void;
  const found = new Promise<IEntry[]>(resolve => (answer = resolve));
  find = () => found;
  const word = words.begin(prompt, 'a');
  words.setGloss(word, '');
  await Promise.resolve();
  expect([...stored.values()].map(({gloss}) => gloss)).toEqual([undefined]);
  list.resume();
  answer([]);
  await word.answer;
  await settled(words);
  expect(saved()).toEqual([['a', []]]);
});

it('a known word that is added all the same is on the card', async () => {
  const {words} = await start(['water', 'moon']);
  find = () => Promise.resolve([{id: 'old', senses: [{id: 'sense', gloss: {en: 'water'}, semanticDomains: []}]}] as unknown as IEntry[]);
  const word = words.begin(words.prompt, 'maji');
  words.setGloss(word, '');
  await word.answer;
  expect(words.words).toEqual([]);
  expect(words.known).toMatchObject({text: 'maji', added: false, prompt: {gloss: 'water', language: 'en'}});
  expect(words.addText(words.known!.prompt, 'maji')).toBe(words.current);
  await settled(words);
  expect(saved()).toEqual([['maji', [{en: 'water'}]]]);
});

it('belongs to the new list at once, also while the dictionary is still read', async () => {
  has('water');
  const {words, list} = await start(['sun']);
  let goOn!: () => void;
  const read = vi.spyOn(api, 'countEntries').mockImplementation(() => new Promise(resolve => (goOn = () => resolve(1))));
  const replaced = list.replace({prompts: ['water', 'moon'], language: 'en'});
  await vi.waitFor(() => expect(at(list)).toBe('water'));
  const word = say(words);
  expect(word.data.gloss).toBe('water');
  goOn();
  await replaced;
  read.mockRestore();
  expect(at(list)).toBe('water'); // not taken away under the person's hands
  await settled(words);
});

it('looks for the words of the new list also when it is chosen while the dictionary is read', async () => {
  const {list} = await start(['sun']);
  list.leave();
  let goOn!: () => void;
  const outlines = api.getEntriesByIds.bind(api);
  const read = vi.spyOn(api, 'getEntriesByIds').mockImplementationOnce(async ids => {
    await new Promise<void>(resolve => (goOn = resolve));
    return outlines(ids);
  });
  has('water');
  list.entriesChanged(['old-water']);
  void list.visit();
  await vi.waitFor(() => expect(goOn).toBeDefined());
  const replaced = list.replace({prompts: ['water', 'moon'], language: 'en'});
  await new Promise(resolve => setTimeout(resolve, 20));
  goOn();
  await replaced;
  read.mockRestore();
  expect(at(list)).toBe('moon');
});

it('gives a sound to no word with the same meaning in another language', async () => {
  const {words, list} = await start(['sol'], 'es');
  const word = words.addPhoto(new File(['photo'], 'photo.jpg', {type: 'image/jpeg'}), words.prompt);
  await list.replace({prompts: ['sol'], language: 'pt'});
  words.current = word;
  expect(say(words)).not.toBe(word);
  await settled(words);
});

it('reads the dictionary at the next arrow when that failed before', async () => {
  vi.spyOn(console, 'error').mockImplementation(() => undefined);
  has('sun');
  failing = 'getEntryOutlines';
  const {list} = await start(['water', 'moon', 'sun', 'star']);
  failing = undefined;
  list.next();
  await vi.waitFor(() => expect(list.unanswered).toBe(3));
  list.next();
  expect(at(list)).toBe('star');
});

it('loads the list at the next visit when that failed before', async () => {
  vi.spyOn(console, 'error').mockImplementation(() => undefined);
  await start(['water', 'moon']);
  const get = vi.spyOn(preferences, 'get').mockRejectedValueOnce(new Error('refused'));
  const {list} = open();
  await list.visit();
  expect(list.loaded).toBe(true);
  expect(list.prompts).toEqual([]);
  await list.visit();
  expect(at(list)).toBe('water');
  get.mockRestore();
});

it('hears of changes after it was reopened with nothing to read', async () => {
  const {list} = await start(['water', 'moon', 'sun']);
  list.close();
  list.resume();
  has('moon');
  list.entriesChanged(['old-moon']);
  await vi.waitFor(() => expect(list.unanswered).toBe(2));
  has('star');
  await list.replace({prompts: ['star', 'sky'], language: 'en'});
  expect(at(list)).toBe('sky');
});

it('knows the words that were typed without the list', async () => {
  const {words, list} = await start(['sun']);
  list.close();
  const word = type(words, 'madzi');
  words.setGloss(word, 'water');
  await settled(words);
  await list.replace({prompts: ['water', 'moon'], language: 'en'});
  expect(at(list)).toBe('moon');
  list.back();
  expect(list.existing.map(({id}) => id)).toEqual([word.id]);
});

it('is quick with 10,000 prompts and 20,000 words', async () => {
  for (let i = 0; i < 20_000; i++) has(`meaning ${i}`);
  const {list} = await start(Array.from({length: 10_000}, (_, i) => `meaning ${i + 15_000}`));
  expect(list.unanswered).toBe(5000);
  const begin = performance.now();
  for (let i = 0; i < 20; i++) list.next();
  expect((performance.now() - begin) / 20).toBeLessThan(100);
});
