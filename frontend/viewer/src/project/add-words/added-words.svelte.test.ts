import {morphTypeChangeProblem} from '$project/data/morph-type-change';
import {MorphTypeKind, type IEntry, type IMiniLcmJsInvokable, type IPicture, type ISemanticDomain} from '$lib/dotnet-types';
import {SaveHandler} from '$lib/services/save-event-service.svelte';
import {flushSync} from 'svelte';
import {beforeEach, describe, expect, it, vi} from 'vitest';
import {AddedWords} from './added-words.svelte';
import type {StoredWord, WordStore} from './word-store';

let entries: Map<string, IEntry>;
let mergedInto: Map<string, string>;
let stored: Map<string, StoredWord>;
let failNext: Record<string, 'before' | 'after' | undefined>;
let files: string[];
let conversionFails: boolean;
let conversions: number;
let languagesKnown: boolean;
let mostConversions: number;

function call<T>(name: string, action: () => T): Promise<T> {
  const fail = failNext[name];
  failNext[name] = undefined;
  if (fail === 'before') return Promise.reject(new Error('refused'));
  const result = action();
  return fail === 'after' ? Promise.reject(new Error('no answer')) : Promise.resolve(result);
}

const api = {
  getEntry: (id: string) => Promise.resolve(structuredClone(entries.get(id))),
  createEntry: (entry: IEntry) => call('createEntry', () => {
    if (entries.has(entry.id)) throw new Error('exists');
    entries.set(entry.id, structuredClone(entry));
  }),
  updateEntry: (_: IEntry, after: IEntry) => call('updateEntry', () => {
    if (morphTypeChangeProblem(entries.get(after.id)!, after.morphType)) throw new Error('Cannot change the morph type');
    entries.set(after.id, structuredClone(after));
  }),
  createPicture: (entryId: string, _: string, picture: IPicture) => call('createPicture', () => entries.get(entryId)!.senses[0].pictures.push(picture)),
  getMergedInto: (id: string) => Promise.resolve(mergedInto.get(id)),
  deleteEntry: (id: string) => Promise.resolve(void entries.delete(id)),
  saveFile: (_: Blob, {filename}: {filename: string}) => call('saveFile', () => {
    files.push(filename);
    return {result: 'SavedLocally', mediaUri: `media/${filename}`};
  }),
} as unknown as IMiniLcmJsInvokable;

const store: WordStore = {
  all: (project) => Promise.resolve([...stored.values()].filter(word => word.project === project)),
  // The browser refuses what it can't clone, such as a proxy from $state. A copy would turn the files into other objects here.
  put: (word) => Promise.resolve(void (structuredClone({...word, recording: undefined, photo: undefined}), stored.set(word.id, {...word}))),
  delete: (id) => Promise.resolve(void stored.delete(id)),
};

function open(project = 'crdt:demo') {
  return openAndClose(project).words;
}

function openAndClose(project = 'crdt:demo') {
  let words!: AddedWords;
  const close = $effect.root(() => void (words = create(project)));
  flushSync();
  return {words, close};
}

/** Web Locks, which the unit tests don't have */
function fakeLocks() {
  const held = new Map<string, Promise<unknown>>();
  return {
    request: async (name: string, options: {ifAvailable?: boolean} | (() => unknown), callback = options as (lock: unknown) => unknown): Promise<unknown> => {
      if (typeof options === 'object' && options.ifAvailable && held.has(name)) return callback(null);
      const result = Promise.resolve(held.get(name)).then(() => callback({name}));
      held.set(name, result);
      return result.finally(() => { if (held.get(name) === result) held.delete(name); });
    },
  };
}

function create(project: string) {
  return new AddedWords({
    api: () => api,
    project,
    languages: () => languagesKnown ? {word: 'seh', gloss: 'en', recording: 'seh-Zxxx-x-audio'} : {},
    languagesReady: () => Promise.resolve(),
    store,
    saveHandler: new SaveHandler(),
    toFlac: async (file) => {
      mostConversions = Math.max(mostConversions, ++conversions);
      await new Promise(resolve => setTimeout(resolve, 20));
      conversions--;
      if (conversionFails) throw new Error('no memory');
      return new File([file], file.name.replace('webm', 'flac'), {type: 'audio/flac'});
    },
  });
}

function record(words: AddedWords, milliseconds = 2000) {
  const recording = words.beginRecording('audio/webm;codecs=opus');
  recording.add(new Blob(['sound']));
  return recording.end(milliseconds);
}

const photo = () => new File(['photo'], 'photo.jpg', {type: 'image/jpeg'});
const settled = (words: AddedWords) => vi.waitFor(() => {
  expect(words.words.every(word => !word.running)).toBe(true);
});
const only = () => {
  expect(entries.size).toBe(1);
  return [...entries.values()][0];
};

beforeEach(() => {
  entries = new Map();
  mergedInto = new Map();
  stored = new Map();
  failNext = {};
  files = [];
  conversionFails = false;
  languagesKnown = true;
  conversions = mostConversions = 0;
  vi.spyOn(console, 'warn').mockImplementation(() => {});
  URL.createObjectURL = () => 'blob:test';
  URL.revokeObjectURL = () => {};
});

describe('what belongs to one word', () => {
  it('ten recordings in a row are ten words', async () => {
    const words = open();
    for (let i = 0; i < 10; i++) record(words);
    await settled(words);
    expect(entries.size).toBe(10);
    expect(new Set([...entries.values()].map(entry => entry.lexemeForm['seh-Zxxx-x-audio'])).size).toBe(10);
    expect(stored.size).toBe(0);
  });

  it.each([true, false])('a photo and a recording are one word, whichever comes first', async (photoFirst) => {
    const words = open();
    if (photoFirst) words.addPhoto(photo());
    record(words);
    if (!photoFirst) words.addPhoto(photo());
    await settled(words);
    expect(only().lexemeForm['seh-Zxxx-x-audio']).toMatch(/\.flac$/);
    expect(only().senses[0].pictures).toHaveLength(1);
    words.addPhoto(photo());
    await settled(words);
    expect(entries.size).toBe(2);
  });

  it('nothing joins a word that is done', async () => {
    const words = open();
    words.addPhoto(photo());
    words.current = undefined;
    record(words);
    await settled(words);
    expect(entries.size).toBe(2);
  });

  it('a slip of the finger is no word', async () => {
    const words = open();
    expect(record(words, 100)).toBeUndefined();
    await settled(words);
    expect(entries.size).toBe(0);
    expect(stored.size).toBe(0);
  });
});

describe('nothing is lost', () => {
  it('adding a word fails, a meaning is typed meanwhile, and trying again saves both', async () => {
    const words = open();
    failNext.createEntry = 'before';
    const word = words.addText(undefined, 'nyumba');
    await settled(words);
    expect(word.status).toBe('failed');
    failNext.createEntry = 'before';
    words.setGloss(word, 'house');
    await settled(words);
    expect(stored.size).toBe(1);

    words.retry(word);
    await settled(words);
    expect(word.status).toBe('saved');
    expect(only()).toMatchObject({lexemeForm: {seh: 'nyumba'}, senses: [{gloss: {en: 'house'}}]});
    expect(stored.size).toBe(0);
  });

  it('an answer that got lost makes no second word', async () => {
    const words = open();
    failNext.createEntry = 'after';
    const word = record(words)!;
    await settled(words);
    expect(word.status).toBe('failed');
    words.retry(word);
    await settled(words);
    expect(word.status).toBe('saved');
    only();
    expect(files).toHaveLength(1);
  });

  it('a lost answer for a photo makes no second photo', async () => {
    const words = open();
    const word = words.addText(undefined, 'nyumba');
    words.setGloss(word, 'house');
    await settled(words);
    failNext.createPicture = 'after';
    words.addPhoto(photo());
    await settled(words);
    expect(word.status).toBe('failed');
    words.retry(word);
    await settled(words);
    expect(only().senses[0].pictures).toHaveLength(1);
  });

  it('recordings are converted one at a time', async () => {
    const words = open();
    for (let i = 0; i < 3; i++) record(words);
    await settled(words);
    expect(entries.size).toBe(3);
    expect(mostConversions).toBe(1);
  });

  it.each(['saveFile', 'createEntry'])('the app closes after %s failed: the next start saves the recording', async (step) => {
    const words = open();
    failNext[step] = 'before';
    record(words);
    await settled(words);
    expect(entries.size).toBe(0);

    const next = open();
    await next.start();
    await settled(next);
    expect(only().lexemeForm['seh-Zxxx-x-audio']).toBeTruthy();
    expect(stored.size).toBe(0);
  });

  it('the app is killed while recording: what was said so far is a word at the next start', async () => {
    const recording = open().beginRecording('audio/webm');
    recording.add(new Blob(['one']));
    await vi.waitFor(() => expect(stored.size).toBe(1));

    const next = open();
    await next.start();
    await settled(next);
    expect(only().lexemeForm['seh-Zxxx-x-audio']).toBeTruthy();
  });

  it('what is added while a word is being saved is on the device at once', async () => {
    const words = open();
    const word = record(words)!;
    words.addPhoto(photo());
    words.setGloss(word, 'house');
    await vi.waitFor(() => expect(stored.get(word.id)).toMatchObject({gloss: 'house', photo: {name: 'photo.jpg'}}), {interval: 1});
    expect(entries.size).toBe(0);
    await settled(words);
    expect(stored.size).toBe(0);
  });

  it('a word waits when the languages of the project cannot be loaded', async () => {
    const words = open();
    languagesKnown = false;
    const word = words.addText(undefined, 'nyumba');
    await settled(words);
    expect(word.status).toBe('failed');
    expect(stored.size).toBe(1);
    languagesKnown = true;
    words.retry(word);
    await settled(words);
    expect(only().lexemeForm.seh).toBe('nyumba');
  });

  it('waiting words stay with their project', async () => {
    failNext.createEntry = 'before';
    const words = open();
    words.addText(undefined, 'nyumba');
    await settled(words);
    const other = open('fwdata:demo');
    await other.start();
    expect(other.words).toEqual([]);
    expect(stored.size).toBe(1);
  });

  it('a word of a window that opened later is taken over too', async () => {
    vi.stubGlobal('navigator', {locks: fakeLocks()});
    const first = openAndClose('crdt:two windows');
    await first.words.start();
    const later = openAndClose('crdt:two windows');
    await later.words.start();
    failNext.saveFile = 'before';
    record(later.words);
    await settled(later.words);
    window.dispatchEvent(new Event('focus'));
    await new Promise(resolve => setTimeout(resolve, 20));
    expect(first.words.words).toEqual([]);

    later.close();
    await new Promise(resolve => setTimeout(resolve, 1200));
    window.dispatchEvent(new Event('focus'));
    await vi.waitFor(() => expect(only().lexemeForm['seh-Zxxx-x-audio']).toBeTruthy());
    await settled(first.words);
    expect(first.words.words).toHaveLength(1);
    first.close();
    vi.unstubAllGlobals();
  });

  it('a word that another window works on is taken over when that window closes', async () => {
    vi.stubGlobal('navigator', {locks: fakeLocks()});
    const {words, close} = openAndClose();
    await words.start();
    failNext.saveFile = 'before';
    record(words);
    await settled(words);

    const next = open();
    await next.start();
    await new Promise(resolve => setTimeout(resolve, 20));
    expect(next.words).toEqual([]);
    close();
    await vi.waitFor(() => expect(only().lexemeForm['seh-Zxxx-x-audio']).toBeTruthy(), {timeout: 3000});
    await settled(next);
    expect(next.words).toHaveLength(1);
    vi.unstubAllGlobals();
  });

  it('a photo added later leaves the text that was corrected elsewhere', async () => {
    const words = open();
    const word = words.addText(undefined, 'nyumab');
    words.setGloss(word, 'huose');
    await settled(words);
    only().lexemeForm.seh = 'nyumba';
    only().senses[0].gloss.en = 'house';
    words.addPhoto(photo());
    await settled(words);
    expect(only()).toMatchObject({lexemeForm: {seh: 'nyumba'}, senses: [{gloss: {en: 'house'}, pictures: [{}]}]});
  });

  it('a recording that cannot be converted is saved as it is', async () => {
    const words = open();
    conversionFails = true;
    record(words);
    await settled(words);
    expect(only().lexemeForm['seh-Zxxx-x-audio']).toMatch(/\.webm$/);
  });

  it('a full device still saves to the project', async () => {
    const words = open();
    vi.spyOn(store, 'put').mockRejectedValue(new Error('full'));
    words.addText(undefined, 'nyumba');
    await settled(words);
    vi.restoreAllMocks();
    only();
  });
});

it('an affix for a photo keeps its marker, as the type of a saved word cannot change', async () => {
  const words = open();
  words.addPhoto(photo());
  await settled(words);
  const word = words.addText(undefined, 'anga', MorphTypeKind.Suffix, '-anga');
  await settled(words);
  expect(word.status).toBe('saved');
  expect(only()).toMatchObject({lexemeForm: {seh: '-anga'}, morphType: MorphTypeKind.Stem});
});

it('a photo with a word can still get another kind of stem', async () => {
  const words = open();
  words.addPhoto(photo());
  const word = words.addText(undefined, 'anga', MorphTypeKind.Stem, 'anga');
  await settled(words);
  words.setWord(word, 'anga', MorphTypeKind.BoundStem, '*anga');
  await settled(words);
  expect(only()).toMatchObject({lexemeForm: {seh: 'anga'}, morphType: MorphTypeKind.BoundStem});
});

describe('taking a word off', () => {
  it('can be put back, and is deleted when something else is added', async () => {
    const words = open();
    const word = words.addText(undefined, 'nyumba');
    await settled(words);
    words.remove(word);
    expect(words.words).toEqual([]);
    only();
    words.putBack();
    expect(words.words).toEqual([word]);

    words.remove(word);
    words.addText(undefined, 'mwezi');
    await settled(words);
    await vi.waitFor(() => expect(only().lexemeForm.seh).toBe('mwezi'));
  });

  it('a word that somebody else deleted does not come back', async () => {
    const words = open();
    const word = words.addText(undefined, 'nyumba');
    await settled(words);
    entries.clear();
    words.setGloss(word, 'house');
    await settled(words);
    expect(entries.size).toBe(0);
    expect(words.words).toEqual([]);
  });
});

describe('the word on the card was changed by somebody else, and then it gets something new', () => {
  it.each(['photo', 'recording'] as const)('a %s for a word that is gone makes it a new word', async (part) => {
    const words = open();
    const word = words.addText(undefined, 'mphasa');
    words.setGloss(word, 'mat');
    await settled(words);
    const goneId = only().id;
    entries.clear();
    if (part === 'photo') words.addPhoto(photo());
    else record(words);
    await settled(words);
    const entry = only();
    expect(entry.id).not.toBe(goneId);
    expect(entry).toMatchObject({lexemeForm: {seh: 'mphasa'}, senses: [{gloss: {en: 'mat'}}]});
    if (part === 'photo') expect(entry.senses[0].pictures).toHaveLength(1);
    else expect(entry.lexemeForm['seh-Zxxx-x-audio']).toBeTruthy();
    expect(words.words).toEqual([word]);
    expect(stored.size).toBe(0);

    words.remove(word);
    words.commitRemoval();
    await vi.waitFor(() => expect(entries.size).toBe(0));
  });

  it('a meaning for a word that was merged is not lost', async () => {
    const words = open();
    const word = words.addText(undefined, 'mphasa');
    await settled(words);
    mergedInto.set(word.id, 'another');
    entries.clear();
    words.setGloss(word, 'mat');
    await settled(words);
    expect(only()).toMatchObject({lexemeForm: {seh: 'mphasa'}, senses: [{gloss: {en: 'mat'}}]});
  });

  it('a photo for a meaning that is in another word now comes with a new meaning', async () => {
    const words = open();
    const word = words.addText(undefined, 'mpeni');
    words.setGloss(word, 'knife');
    await settled(words);
    const [moved] = only().senses.splice(0);
    words.addPhoto(photo());
    await settled(words);
    const [sense] = only().senses;
    expect(sense.id).not.toBe(moved.id);
    expect(sense).toMatchObject({gloss: {en: 'knife'}});
    expect(sense.pictures).toHaveLength(1);
  });

  it('the new word shares no id with the old one, whose parts are in another word now', async () => {
    const words = open();
    words.addPhoto(photo());
    await settled(words);
    const before = only();
    mergedInto.set(before.id, 'another');
    entries.clear();
    record(words);
    await settled(words);
    const [sense] = only().senses;
    expect(sense.id).not.toBe(before.senses[0].id);
    expect(sense.pictures).toMatchObject([{mediaUri: before.senses[0].pictures[0].mediaUri}]);
    expect(sense.pictures[0].id).not.toBe(before.senses[0].pictures[0].id);
  });

  it('is on the device under its new id before the old one is forgotten', async () => {
    const words = open();
    const word = words.addText(undefined, 'mphasa');
    await settled(words);
    const goneId = word.id;
    entries.clear();
    let storedThen: string[] = [];
    const deleting = vi.spyOn(store, 'delete').mockImplementation((id) => {
      if (id === goneId) storedThen = [...stored.keys()];
      return Promise.resolve(void stored.delete(id));
    });
    words.addPhoto(photo());
    await settled(words);
    expect(storedThen).toContain(word.id);
    deleting.mockRestore();
  });

  it('a word with a topic stays on the device until it is saved', async () => {
    const domains = $state([{id: 'topic', code: '2.1', name: {en: 'Body'}}] as unknown as ISemanticDomain[]);
    const words = open();
    words.topic = domains[0];
    failNext.createEntry = 'before';
    words.addText(undefined, 'ulimi');
    await settled(words);
    expect([...stored.values()]).toMatchObject([{word: 'ulimi', topic: {id: 'topic', code: '2.1'}}]);
  });

  it('a meaning typed after the topic was moved to another word with its meaning is not lost', async () => {
    const words = open();
    words.topic = {id: 'topic'} as ISemanticDomain;
    const word = words.addText(undefined, 'mpeni');
    await settled(words);
    const [moved] = only().senses.splice(0);
    words.setGloss(word, 'knife');
    await settled(words);
    expect(only().senses).toMatchObject([{gloss: {en: 'knife'}, semanticDomains: [{id: 'topic'}]}]);
    expect(only().senses[0].id).not.toBe(moved.id);
  });
});

it('the card shows an affix with its hyphen', () => {
  expect(open().addText(undefined, 'ku', MorphTypeKind.Suffix, '-ku').word).toBe('-ku');
});
