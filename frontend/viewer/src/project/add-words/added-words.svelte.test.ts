import {morphTypeChangeProblem} from '$project/data/morph-type-change';
import {MorphTypeKind, type IEntry, type IMiniLcmJsInvokable, type IPicture, type ISemanticDomain} from '$lib/dotnet-types';
import {defaultSense} from '$lib/utils';
import {mergeEdit, same} from '$lib/entry-editor/merge-edit';
import {AppNotification} from '$lib/notifications/notifications';
import {SaveHandler} from '$lib/services/save-event-service.svelte';
import {ConnectionLostError} from '$lib/services/backend-connection';
import {flushSync} from 'svelte';
import {afterEach, beforeEach, describe, expect, it, vi, type MockInstance} from 'vitest';
import {AddedWords, WordsByUser, type AddedWord} from './added-words.svelte';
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
let topics: [senseId: string, topicId: string][];
/** By text. Without one the dictionary is searched. */
let searches: Map<string, () => Promise<IEntry[]>>;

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
  updateEntryIfUnchanged: async (before: IEntry, after: IEntry) => {
    const {merged, conflicts} = mergeEdit(before, after, entries.get(after.id)!);
    if (conflicts.length) return null;
    await call('updateEntry', () => {
      if (morphTypeChangeProblem(entries.get(after.id)!, merged.morphType)) throw new Error('Cannot change the morph type');
      entries.set(after.id, structuredClone(merged));
    });
    return merged;
  },
  createPicture: (entryId: string, _: string, picture: IPicture) => call('createPicture', () => entries.get(entryId)!.senses[0].pictures.push(picture)),
  addSemanticDomainToSense: (senseId: string, {id}: ISemanticDomain) => call('addSemanticDomainToSense', () => topics.push([senseId, id])),
  getMergedInto: (id: string) => Promise.resolve(mergedInto.get(id)),
  deleteEntryIfUnchanged: (seen: IEntry) => call('deleteEntry', () => {
    if (!same(seen, entries.get(seen.id) ?? seen)) return false;
    entries.delete(seen.id);
    return true;
  }),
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

function open(project = 'crdt:demo', user?: string) {
  return openAndClose(project, user).words;
}

function openAndClose(project = 'crdt:demo', user?: string) {
  let words!: AddedWords;
  const close = $effect.root(() => void (words = create(project, user)));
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

function create(project: string, user?: string | (() => string | undefined)) {
  return new AddedWords({
    user: () => typeof user === 'function' ? user() : user,
    api: () => api,
    find: (text) => searches.get(text)?.() ?? Promise.resolve([...entries.values()].filter(({lexemeForm}) => lexemeForm.seh === text)),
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
  searches = new Map();
  topics = [];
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

  it('what was said so far stays on the device when its word is saved meanwhile', async () => {
    const words = open();
    const word = words.addText(undefined, 'kali');
    const recording = words.beginRecording('audio/webm');
    recording.add(new Blob(['sound']));
    await settled(words);
    expect(word.status).toBe('saved');
    expect(stored.get(word.id)?.recording?.pieces).toHaveLength(1);
    recording.end(2000);
    await settled(words);
    expect(only().lexemeForm['seh-Zxxx-x-audio']).toBeTruthy();
    expect(stored.size).toBe(0);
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

  it('a word that two windows wait for goes to one of them', async () => {
    vi.stubGlobal('navigator', {locks: fakeLocks()});
    stored.set('waits', {id: 'waits', senseId: 'sense', pictureId: 'picture', project: 'crdt:demo', session: 'before', addedAt: 1, word: 'kali', unchecked: true});
    searches.set('kali', () => new Promise(() => {}));
    let close!: (value?: unknown) => void;
    void navigator.locks.request('add-words:before', () => new Promise(resolve => (close = resolve)));
    const windows = [open(), open()];
    await Promise.all(windows.map(words => words.start()));
    close();
    await vi.waitFor(() => expect(windows.flatMap(({words}) => words)).not.toEqual([]));
    await new Promise(resolve => setTimeout(resolve, 20));
    expect(windows.flatMap(({words}) => words).map(({text}) => text)).toEqual(['kali']);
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

  it.each<[string, (entry: IEntry) => void]>([
    ['a note', entry => { entry.note.en = {spans: [{text: 'a note', ws: 'en'}]}; }],
    ['a meaning', entry => { entry.senses.push({...defaultSense(entry.id), gloss: {en: 'home'}}); }],
    ['a gloss in another language', entry => { entry.senses[0].gloss.fr = 'maison'; }],
    ['a definition', entry => { entry.senses[0].definition.en = {spans: [{text: 'where people live', ws: 'en'}]}; }],
    ['a caption', entry => { entry.senses[0].pictures[0].caption.en = {spans: [{text: 'our house', ws: 'en'}]}; }],
    ['a custom field', entry => { entry.customFields = {texts: {field: {en: {spans: [{text: 'custom', ws: 'en'}]}}}}; }],
  ])('a word that got %s in the dictionary stays', async (_, change) => {
    const words = open();
    const word = words.addText(undefined, 'nyumba');
    words.setGloss(word, 'house');
    words.addPhoto(photo());
    record(words);
    await settled(words);
    change(only());
    words.remove(word);
    words.commitRemoval();
    await vi.waitFor(() => expect(words.words).toEqual([word]));
    only();
    expect(word.status).toBe('saved');
  });

  it('what could not be saved is saved after all when the word stays', async () => {
    const words = open();
    const word = words.addText(undefined, 'nyumba');
    await settled(words);
    failNext.updateEntry = 'before';
    words.setGloss(word, 'house');
    await settled(words);
    only().note.en = {spans: [{text: 'a note', ws: 'en'}]};
    words.remove(word);
    words.commitRemoval();
    await vi.waitFor(() => expect(words.words).toMatchObject([{status: 'saved', gloss: 'house'}]));
    expect(only()).toMatchObject({senses: [{gloss: {en: 'house'}}]});
    expect(stored.size).toBe(0);
  });

  it('the own text is not taken for that of somebody else when its answer was lost and the correction failed', async () => {
    const words = open();
    failNext.createEntry = 'after';
    const word = words.addText(undefined, 'nyumb');
    await settled(words);
    failNext.updateEntry = 'before';
    words.setWord(word, 'nyumba');
    await settled(words);
    expect(only().lexemeForm.seh).toBe('nyumb');
    words.remove(word);
    words.commitRemoval();
    await vi.waitFor(() => expect(entries.size).toBe(0));
    expect(words.words).toEqual([]);
  });

  it('a word with everything that this page can add is deleted', async () => {
    const words = open();
    words.topic = {id: 'topic', code: '6.5', name: {en: 'Working with buildings'}, abbreviation: {}, description: {}, predefined: true};
    const word = words.addText(undefined, 'nyumba');
    words.setGloss(word, 'house');
    words.addPhoto(photo());
    record(words);
    await settled(words);
    expect(only().senses[0]).toMatchObject({pictures: [{}], semanticDomains: [{id: 'topic'}]});
    words.remove(word);
    words.commitRemoval();
    await vi.waitFor(() => expect(entries.size).toBe(0));
    expect(words.words).toEqual([]);
  });

  describe('and then the app is closed', () => {
    beforeEach(() => void vi.stubGlobal('navigator', {locks: fakeLocks()}));
    afterEach(() => void vi.unstubAllGlobals());

    /** Killed: nothing is finished, and somebody else gets the lock at once */
    const restart = async () => {
      vi.stubGlobal('navigator', {locks: fakeLocks()});
      const words = open();
      await words.start();
      return words;
    };
    async function removed(change?: (words: AddedWords) => void) {
      const words = open();
      await words.start();
      const word = words.addText(undefined, 'nyumba');
      words.setGloss(word, 'house');
      record(words);
      await settled(words);
      words.remove(word);
      change?.(words);
      only();
      return words;
    }

    it('it is deleted at the next start', async () => {
      await removed();
      const words = await restart();
      await vi.waitFor(() => expect(entries.size + stored.size).toBe(0));
      expect(words.words).toEqual([]);
    });

    it('it stays when it was put back', async () => {
      await removed(words => words.putBack());
      expect(stored.size).toBe(0);
      const words = await restart();
      await settled(words);
      only();
    });

    it('it stays when somebody else writes in it just before it is deleted', async () => {
      await removed();
      vi.spyOn(api, 'deleteEntryIfUnchanged').mockImplementationOnce((seen) => {
        only().lexemeForm.seh = 'nyumba yanga'; // after the last look at the word
        return api.deleteEntryIfUnchanged(seen);
      });
      const words = await restart();
      await vi.waitFor(() => expect(words.words).toMatchObject([{status: 'saved', word: 'nyumba'}]));
      expect(only().lexemeForm.seh).toBe('nyumba yanga');
    });

    it('it comes back as failed when that is refused, though nobody changed it', async () => {
      await removed();
      const deleteEntry = vi.spyOn(api, 'deleteEntryIfUnchanged').mockImplementation(() =>
        deleteEntry.mock.calls.length < 50 ? Promise.resolve(false) : Promise.reject(new Error('endless')));
      const words = await restart();
      await vi.waitFor(() => expect(words.words).toMatchObject([{status: 'failed', word: 'nyumba'}]));
      expect(deleteEntry.mock.calls.length).toBeLessThan(10);
      deleteEntry.mockRestore();
    });

    it('it stays when somebody else wrote more in it', async () => {
      await removed();
      only().lexemeForm.seh = 'nyumba yanga';
      const words = await restart();
      await vi.waitFor(() => expect(words.words).toMatchObject([{status: 'saved', word: 'nyumba'}]));
      only();
      expect(stored.size).toBe(0);
    });

    it('it is deleted when it was still being saved', async () => {
      const words = open();
      const word = words.addPhoto(photo());
      words.remove(word);
      await word.running;
      only();
      expect(stored.get(word.id)).toMatchObject({removed: true, saved: {photo: 'media/photo.jpg'}});
      await restart();
      await vi.waitFor(() => expect(entries.size + stored.size).toBe(0));
    });

    it('one that was not saved yet is saved when it was put back', async () => {
      failNext.createEntry = 'before';
      const words = open();
      const word = words.addPhoto(photo());
      await settled(words);
      failNext.createEntry = 'before';
      words.remove(word);
      words.putBack();
      await settled(words);
      expect(entries.size).toBe(0);
      await settled(await restart());
      await vi.waitFor(() => expect(only().senses[0].pictures).toHaveLength(1));
    });

    it('it is deleted when that failed before', async () => {
      const words = await removed();
      failNext.deleteEntry = 'before';
      words.commitRemoval();
      await vi.waitFor(() => expect(words.words).toMatchObject([{status: 'failed'}]));
      await restart();
      await vi.waitFor(() => expect(entries.size + stored.size).toBe(0));
    });

    it('it is deleted when that failed and the connection is back', async () => {
      const words = await removed();
      failNext.deleteEntry = 'before';
      words.commitRemoval();
      await vi.waitFor(() => expect(words.words).toMatchObject([{status: 'failed'}]));
      words.retryAll();
      expect(words.words).toEqual([]);
      await vi.waitFor(() => expect(entries.size + stored.size).toBe(0));
    });

    it.each(['at once', 'after the removal failed'])('the same word typed again is not lost (%s)', async (when) => {
      const words = await removed();
      if (when !== 'at once') {
        failNext.deleteEntry = 'before';
        words.commitRemoval();
        await vi.waitFor(() => expect(words.words).toMatchObject([{status: 'failed'}]));
      }
      const again = words.begin(undefined, 'nyumba');
      words.setGloss(again, 'house');
      await again.answer;
      await settled(words);
      words.retryAll();
      await settled(await restart());
      expect(only()).toMatchObject({lexemeForm: {seh: 'nyumba'}, senses: [{gloss: {en: 'house'}}]});
    });

    it('a word that is corrected to its text is not lost', async () => {
      const words = open();
      await words.start();
      const first = words.addText(undefined, 'nyumba');
      await settled(words);
      const next = words.begin(undefined, 'nyumb');
      words.remove(first);
      words.change(next, 'nyumba');
      words.setGloss(next, '');
      await next.answer;
      await settled(words);
      words.commitRemoval();
      await vi.waitFor(() => expect(stored.size).toBe(0));
      expect(only().lexemeForm.seh).toBe('nyumba');
    });

    it('it stays when trying again was pressed after that failed', async () => {
      const words = await removed();
      failNext.deleteEntry = 'before';
      words.commitRemoval();
      await vi.waitFor(() => expect(words.words).toMatchObject([{status: 'failed'}]));
      words.retry(words.words[0]);
      await settled(words);
      await settled(await restart());
      only();
    });

    it('the field for the next word does not bring it back', async () => {
      const first = open();
      const word = first.addText(undefined, 'nyumba');
      await settled(first);
      const inTheField = {...word.data, saved: undefined};
      first.remove(word);
      vi.stubGlobal('navigator', {locks: fakeLocks()});
      const words = open();
      void words.start();
      const resumed = await words.resume(inTheField);
      await resumed.answer;
      expect(resumed.existing).toEqual([]);
      await vi.waitFor(() => expect(entries.size + stored.size).toBe(0));
      expect(words.words).toEqual([]);
    });

    it('another window leaves it alone as long as it can be put back here', async () => {
      const words = await removed();
      const other = open();
      await other.start();
      await new Promise(resolve => setTimeout(resolve, 50));
      only();
      words.putBack();
      expect(other.words).toEqual([]);
    });
  });

  it('a word that somebody else deleted does not come back', async () => {
    const words = open();
    const word = words.addText(undefined, 'nyumba');
    await settled(words);
    entries.clear();
    const told = vi.spyOn(AppNotification, 'error');
    words.setGloss(word, 'house');
    await settled(words);
    expect(entries.size).toBe(0);
    expect(words.words).toEqual([]);
    expect(told).toHaveBeenCalledExactlyOnceWith('"nyumba" was deleted while you were changing it. Your last changes were not saved.', 'house', 'house');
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

  it('a word for a photo that got one in the dictionary becomes a word of its own', async () => {
    const words = open();
    const word = words.addPhoto(photo());
    await settled(words);
    const other = only();
    other.lexemeForm.seh = 'mkono';
    other.senses[0].gloss.en = 'arm';
    words.addText(undefined, 'dzanja');
    words.setGloss(word, 'hand');
    await settled(words);
    const all = [...entries.values()];
    expect(all.map(({lexemeForm, senses}) => [lexemeForm.seh, ...senses.map(({gloss, pictures}) => [gloss.en, pictures.length])]))
      .toEqual([['mkono', ['arm', 1]], ['dzanja', ['hand', 1]]]);
    expect(all[1].id).toBe(word.id);
    expect(words.words).toEqual([word]);
  });

  it('a recording does not replace the one that somebody else made', async () => {
    const words = open();
    words.addText(undefined, 'mkono');
    await settled(words);
    only().lexemeForm['seh-Zxxx-x-audio'] = 'media/theirs';
    record(words);
    await settled(words);
    const recordings = [...entries.values()].map(({lexemeForm}) => lexemeForm['seh-Zxxx-x-audio']);
    expect(recordings).toEqual(['media/theirs', expect.stringMatching(/flac$/)]);
  });

  it('a meaning comes beside the one that somebody else wrote', async () => {
    const words = open();
    const word = words.addText(undefined, 'mkono');
    words.addPhoto(photo());
    await settled(words);
    only().senses[0].gloss.en = 'arm';
    words.setGloss(word, 'hand');
    await settled(words);
    expect(only().senses.map(({gloss}) => gloss.en)).toEqual(['arm', 'hand']);
  });

  it('a correction does not replace the one that somebody else made', async () => {
    const words = open();
    const word = words.addText(undefined, 'nyumb');
    await settled(words);
    const {id} = only();
    entries.get(id)!.lexemeForm.seh = 'nyumbani';
    words.setWord(word, 'nyumba');
    await settled(words);
    expect([...entries.values()].map(({lexemeForm}) => lexemeForm.seh)).toEqual(['nyumbani', 'nyumba']);
  });

  it('a correction replaces the own text, of which the answer got lost', async () => {
    const words = open();
    failNext.createEntry = 'after';
    const word = words.addText(undefined, 'nyumb');
    await settled(words);
    words.setWord(word, 'nyumba');
    await settled(words);
    expect(only().lexemeForm.seh).toBe('nyumba');
  });

  it('a word that somebody else writes while the photo is being saved stays', async () => {
    const words = open();
    record(words);
    await settled(words);
    words.setGloss(words.current!, 'chair');
    await settled(words);
    vi.spyOn(api, 'updateEntryIfUnchanged').mockImplementationOnce((before, after) => {
      entries.get(after.id)!.lexemeForm.seh = 'kiti'; // after the last look at the word
      return api.updateEntryIfUnchanged(before, after);
    });
    words.addPhoto(photo());
    words.addText(undefined, 'benchi');
    await settled(words);
    expect([...entries.values()].map(({lexemeForm}) => lexemeForm.seh)).toEqual(['kiti', 'benchi']);
  });

  it('a word fails when it is refused, though nobody changed it', async () => {
    const words = open();
    const word = words.addText(undefined, 'nyumb');
    await settled(words);
    const update = vi.spyOn(api, 'updateEntryIfUnchanged').mockImplementation(() =>
      update.mock.calls.length < 50 ? Promise.resolve(undefined as never) : Promise.reject(new Error('endless')));
    words.setWord(word, 'nyumba');
    await vi.waitFor(() => expect(word.status).toBe('failed'));
    expect(update.mock.calls.length).toBeLessThan(10);
    update.mockRestore();
    words.retry(word);
    await settled(words);
    expect(only().lexemeForm.seh).toBe('nyumba');
  });

  it('the same word from somebody else stays one', async () => {
    const words = open();
    words.addPhoto(photo());
    await settled(words);
    only().lexemeForm.seh = 'mkono';
    words.addText(undefined, 'mkono');
    await settled(words);
    expect(only().lexemeForm.seh).toBe('mkono');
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

  it('a correction does not replace the one that somebody else made after an answer got lost', async () => {
    const words = open();
    failNext.createEntry = 'after';
    const word = words.addText(undefined, 'nyumb');
    await settled(words);
    only().lexemeForm.seh = 'nyumbani';
    words.setWord(word, 'nyumba');
    await settled(words);
    expect([...entries.values()].map(({lexemeForm}) => lexemeForm.seh)).toEqual(['nyumbani', 'nyumba']);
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

/** A search with a late answer */
function search(text: string) {
  let answer!: (found: IEntry[]) => void;
  const found = new Promise<IEntry[]>(resolve => (answer = resolve));
  searches.set(text, () => found);
  return answer;
}

describe('nobody knows yet whether the dictionary has a typed word', () => {
  const ulimi = () => ({id: 'old', senses: [{id: 'old sense', gloss: {en: 'Tongue'}, semanticDomains: []}]}) as unknown as IEntry;

  async function typeTwo(words: AddedWords) {
    const answers = ['moto', 'mwezi'].map(search);
    const added = ['moto', 'mwezi'].map((text) => {
      const word = words.begin(undefined, text);
      words.setGloss(word, `${text} meaning`);
      return word;
    });
    await Promise.resolve();
    return {added, answers};
  }

  for (const [what, take] of [['photo', (words: AddedWords) => words.addPhoto(photo())], ['recording', (words: AddedWords) => record(words)]] as const) {
    it(`a ${what} goes to the last one typed`, async () => {
      const words = open();
      const {added, answers} = await typeTwo(words);
      expect(take(words)).toBe(added[1]);
      expect(words.current).toBe(added[1]);
      answers.forEach(answer => answer([]));
      await Promise.all(added.map(({answer}) => answer));
      await settled(words);
      const saved = [...entries.values()].map(({lexemeForm, senses}) => [lexemeForm.seh, senses.length, senses[0].gloss.en, senses[0].pictures.length + Number(!!lexemeForm['seh-Zxxx-x-audio'])]);
      expect(saved.sort()).toEqual([['moto', 1, 'moto meaning', 0], ['mwezi', 1, 'mwezi meaning', 1]]);
      expect(words.current).toBe(added[1]);
      expect(stored.size).toBe(0);
    });
  }

  it('a late answer changes neither the word on the card nor what is on it', async () => {
    const words = open();
    const {added, answers} = await typeTwo(words);
    words.current = undefined; // it is done
    const next = words.addPhoto(photo());
    answers.forEach(answer => answer([]));
    await Promise.all(added.map(({answer}) => answer));
    await settled(words);
    expect(words.current).toBe(next);
    expect(next.word).toBeUndefined();
    expect(entries.size).toBe(3);
  });

  it('it gets the topic that was chosen when it was typed', async () => {
    const words = open();
    words.topic = {id: 'first'} as ISemanticDomain;
    const answer = search('moto');
    const word = words.begin(undefined, 'moto');
    words.topic = {id: 'second'} as ISemanticDomain;
    answer([]);
    await word.answer;
    await settled(words);
    expect(only().senses[0].semanticDomains).toEqual([{id: 'first'}]);
  });

  it('the device keeps it before its meaning is typed', async () => {
    const words = open();
    const answer = search('ulimi');
    const word = words.begin(undefined, 'ulimi');
    expect([...stored.values()]).toMatchObject([{word: 'ulimi', unchecked: true}]);
    answer([ulimi()]);
    await word.answer;
    expect(stored.size + entries.size).toBe(0);
    expect(words.known).toBeUndefined();
  });

  it('the device keeps a complete one, and forgets it when the dictionary has it', async () => {
    const words = open();
    const answer = search('ulimi');
    const word = words.begin(undefined, 'ulimi');
    words.setGloss(word, 'tongue');
    expect([...stored.values()]).toMatchObject([{word: 'ulimi', gloss: 'tongue'}]);
    answer([ulimi()]);
    await word.answer;
    expect(word.existing).toHaveLength(1);
    expect(words.words).toEqual([]);
    expect(words.current).toBeUndefined();
    expect(stored.size + entries.size).toBe(0);
  });

  it('the word before is on the card again when the dictionary has the ones after it', async () => {
    const words = open();
    const before = words.addText(undefined, 'moto');
    const answer = search('ulimi');
    const added = [1, 2].map(() => words.begin(undefined, 'ulimi'));
    expect(words.current).toBe(added[1]);
    answer([ulimi()]);
    await added[1].answer;
    expect(words.current).toBe(before);
    expect(words.words).toEqual([before]);
  });

  it('the same text while the first one is being saved is one word', async () => {
    const words = open();
    const first = words.addPhoto(photo());
    words.setWord(first, 'moto');
    words.current = undefined;
    const second = words.begin(undefined, 'moto');
    await second.answer;
    await settled(words);
    expect(second.existing).toHaveLength(1);
    expect(only().id).toBe(first.id);
  });

  it('the same text twice before anything is answered is one word', async () => {
    const words = open();
    const [, second] = ['moto', 'moto'].map(text => words.begin(undefined, text));
    await second.answer;
    await settled(words);
    expect(entries.size).toBe(1);
  });

  it('the word before does not come back when this one was done already', async () => {
    const words = open();
    const before = words.addText(undefined, 'moto');
    const answer = search('ulimi');
    const word = words.begin(undefined, 'ulimi');
    words.current = undefined; // the green button
    answer([ulimi()]);
    await word.answer;
    expect(words.words).toEqual([before]);
    expect(words.current).toBeUndefined();
  });

  it('one that the dictionary has with another meaning is added', async () => {
    const words = open();
    const answer = search('ulimi');
    const word = words.begin(undefined, 'ulimi');
    words.setGloss(word, 'language');
    answer([ulimi()]);
    await word.answer;
    await settled(words);
    expect(only().senses[0].gloss.en).toBe('language');
  });

  it('one that the dictionary has is added after all when it got a photo', async () => {
    const words = open();
    const answer = search('ulimi');
    const word = words.begin(undefined, 'ulimi');
    words.addPhoto(photo());
    answer([ulimi()]);
    await word.answer;
    words.setGloss(word, 'tongue');
    await settled(words);
    expect(word.existing).toBeUndefined();
    expect(word.twins).toHaveLength(1);
    expect(only()).toMatchObject({lexemeForm: {seh: 'ulimi'}, senses: [{gloss: {en: 'tongue'}, pictures: [{}]}]});
  });

  for (const [length, count] of [[2000, 1], [100, 0]]) {
    it(`the answer comes during a recording of ${length} ms`, async () => {
      const words = open();
      const answer = search('ulimi');
      const word = words.begin(undefined, 'ulimi');
      let end!: () => void;
      void words.capture(() => new Promise<void>(resolve => (end = resolve)));
      answer([ulimi()]);
      await new Promise(resolve => setTimeout(resolve));
      const recording = words.beginRecording('audio/webm');
      recording.add(new Blob(['sound']));
      await new Promise(resolve => setTimeout(resolve));
      recording.end(length);
      end();
      await word.answer;
      await settled(words);
      expect([entries.size, words.words.length, stored.size]).toEqual([count, count, 0]);
      if (count) expect(only().lexemeForm).toMatchObject({'seh': 'ulimi', 'seh-Zxxx-x-audio': expect.any(String) as string});
    });
  }

  it('the answer comes while a photo is chosen, and that takes long to be made smaller', async () => {
    const words = open();
    const before = words.addText(undefined, 'moto');
    const answer = search('ulimi');
    const word = words.begin(undefined, 'ulimi');
    let choose!: () => void;
    let prepared!: () => void;
    void words.capture(() => new Promise<void>(resolve => (choose = resolve)));
    answer([ulimi()]);
    await new Promise(resolve => setTimeout(resolve));
    const taken = words.capture(() => new Promise<void>(resolve => (prepared = resolve)).then(() => words.addPhoto(photo())));
    choose();
    await new Promise(resolve => setTimeout(resolve));
    prepared();
    expect(await taken).toBe(word);
    await settled(words);
    expect(before.data.photo).toBeUndefined();
  });

  it('a slip of the finger does not take a complete one off the device', async () => {
    const words = open();
    search('moto');
    words.setGloss(words.begin(undefined, 'moto'), 'fire');
    record(words, 100);
    await Promise.resolve();
    expect([...stored.values()]).toMatchObject([{word: 'moto', gloss: 'fire'}]);
    expect([...stored.values()][0].recording).toBeUndefined();
  });

  it('a slip of the finger or the way back does not take one without a meaning off the device', async () => {
    const words = open();
    search('moto');
    const word = words.begin(undefined, 'moto');
    record(words, 100);
    await Promise.resolve();
    const kept = () => [...stored.values()].map(({word, recording, removed}) => [word, !!recording, !!removed]);
    expect(kept()).toEqual([['moto', false, false]]);
    words.remove(word);
    words.putBack();
    await Promise.resolve();
    expect(kept()).toEqual([['moto', false, false]]);
  });

  it('a photo was there first: the word is added, and says that the dictionary has it', async () => {
    const words = open();
    searches.set('ulimi', () => Promise.resolve([ulimi()]));
    const photographed = words.addPhoto(photo());
    const word = words.begin(undefined, 'ulimi');
    expect(word).toBe(photographed);
    await word.answer;
    await settled(words);
    expect(word.twins).toHaveLength(1);
    expect(only().lexemeForm.seh).toBe('ulimi');
  });

  it('a saved word that gets the text of another one stays, and says that the dictionary has it', async () => {
    const words = open();
    const word = words.begin(undefined, 'ulim');
    await word.answer;
    await settled(words);
    searches.set('ulimi', () => Promise.resolve([{...ulimi(), id: word.id}, ulimi()]));
    words.change(word, 'ulimi');
    await word.answer;
    await settled(words);
    expect(word.twins).toMatchObject([{id: ulimi().id}]);
    expect(only().lexemeForm.seh).toBe('ulimi');
  });

  it('a corrected text counts, whatever the answer for the first one is', async () => {
    const words = open();
    const answer = search('ulimi');
    const word = words.begin(undefined, 'ulimi');
    words.change(word, 'ulima');
    answer([ulimi()]);
    await word.answer;
    await settled(words);
    expect(only().lexemeForm.seh).toBe('ulima');
  });

  describe('the app was closed before the answer', () => {
    /** Until then, an answer that a test gives after opening again could still reach the closed one */
    const asked = () => new Promise(resolve => setTimeout(resolve));

    async function closeAndOpen(gloss: string, topic?: ISemanticDomain) {
      search('ulimi');
      const words = open();
      words.topic = topic;
      words.setGloss(words.begin(undefined, 'ulimi'), gloss);
      await asked();
      expect([...stored.values()]).toMatchObject([{word: 'ulimi', unchecked: true}]);
      searches.clear();
      return open();
    }

    it('one that the dictionary has is not added, and that is told', async () => {
      entries.set('old', ulimi());
      const words = await closeAndOpen('tongue');
      searches.set('ulimi', () => Promise.resolve([ulimi()]));
      await words.start();
      await vi.waitFor(() => expect(words.known).toMatchObject({text: 'ulimi', gloss: 'tongue', added: false}));
      expect([...entries.keys()]).toEqual(['old']);
      expect(stored.size).toBe(0);
    });

    it('one that the dictionary does not have is added', async () => {
      const words = await closeAndOpen('tongue');
      await words.start();
      await vi.waitFor(() => expect(stored.size).toBe(0));
      expect(only()).toMatchObject({lexemeForm: {seh: 'ulimi'}, senses: [{gloss: {en: 'tongue'}}]});
      expect(words.known).toBeUndefined();
    });

    it('the same one twice is added once', async () => {
      search('moto');
      let words = open();
      for (let i = 0; i < 2; i++) words.setGloss(words.begin(undefined, 'moto'), 'fire');
      await asked();
      expect(stored.size).toBe(2);
      searches.clear();
      words = open();
      await words.start();
      await vi.waitFor(() => expect(stored.size).toBe(0));
      expect(only().lexemeForm.seh).toBe('moto');
    });

    it('one that was being recorded is added with what was said', async () => {
      search('ulimi');
      const before = open();
      before.begin(undefined, 'ulimi');
      before.beginRecording('audio/webm').add(new Blob(['sound']));
      await asked();
      searches.set('ulimi', () => Promise.resolve([ulimi()]));
      await open().start();
      await vi.waitFor(() => expect(stored.size).toBe(0));
      expect(only().lexemeForm).toMatchObject({'seh': 'ulimi', 'seh-Zxxx-x-audio': expect.any(String) as string});
    });

    it('the topic goes to the meaning that the dictionary has', async () => {
      const topic = {id: 'topic', code: '2.1'} as ISemanticDomain;
      const words = await closeAndOpen('tongue', topic);
      searches.set('ulimi', () => Promise.resolve([ulimi()]));
      await words.start();
      await vi.waitFor(() => expect(stored.size).toBe(0));
      expect(topics).toEqual([['old sense', 'topic']]);
    });
  });

  it('a topic that cannot be added to the word in the dictionary waits on the device', async () => {
    const words = open();
    words.topic = {id: 'topic', code: '2.1'} as ISemanticDomain;
    failNext.addSemanticDomainToSense = 'before';
    searches.set('ulimi', () => Promise.resolve([ulimi()]));
    const word = words.begin(undefined, 'ulimi');
    await word.answer;
    words.setGloss(word, 'tongue');
    await word.answer;
    expect(word.status).toBe('failed');
    expect(words.words).toEqual([word]);
    expect([...stored.values()]).toMatchObject([{word: 'ulimi', topic: {id: 'topic'}}]);
    words.retryAll();
    await word.answer;
    expect(topics).toEqual([['old sense', 'topic']]);
    expect([words.words.length, stored.size, entries.size]).toEqual([0, 0, 0]);
    expect(words.known).toMatchObject({text: 'ulimi', added: false});
  });

  it('the connection is lost during the search: the dictionary is asked again', async () => {
    const words = open();
    searches.set('ulimi', () => Promise.reject(new ConnectionLostError()));
    const word = words.begin(undefined, 'ulimi');
    words.setGloss(word, 'tongue');
    await word.answer;
    expect(word.status).toBe('failed');
    expect(stored.size).toBe(1);
    searches.set('ulimi', () => Promise.resolve([ulimi()]));
    words.retryAll();
    await word.answer;
    expect([words.words.length, stored.size, entries.size]).toEqual([0, 0, 0]);
  });

  it('one that is removed and put back is added', async () => {
    const words = open();
    const answer = search('moto');
    const word = words.begin(undefined, 'moto');
    words.remove(word);
    answer([]);
    await word.answer;
    expect(entries.size).toBe(0);
    words.putBack();
    await word.answer;
    await settled(words);
    expect(only().lexemeForm.seh).toBe('moto');
  });
});

describe('goes on with a word after the app was closed', () => {
  const texts = (word: AddedWord) => ({...word.data, recording: undefined, photo: undefined, saved: undefined});

  async function saveAndClose() {
    const words = open();
    const word = words.addText(undefined, 'moto');
    await settled(words);
    return texts(word);
  }

  it('a photo goes to it, although the backend has not found it yet', async () => {
    const data = await saveAndClose();
    const words = open();
    const word = await words.resume(data);
    expect(words.addPhoto(photo())).toBe(word);
    words.setGloss(word, 'fire');
    await settled(words);
    expect(only()).toMatchObject({lexemeForm: {seh: 'moto'}, senses: [{gloss: {en: 'fire'}, pictures: [{}]}]});
  });

  it('another photo is added to the one it had already', async () => {
    let words = open();
    const {data} = words.addText(undefined, 'moto');
    words.addPhoto(photo());
    await settled(words);
    words = open();
    await words.resume({...data, recording: undefined, photo: undefined, saved: undefined});
    words.addPhoto(photo());
    await settled(words);
    expect(only().senses[0].pictures).toHaveLength(2);
  });

  it('a word whose photo is still on the device keeps it', async () => {
    const data = await saveAndClose();
    stored.set(data.id, {...data, photo: {pieces: [photo()], type: 'image/jpeg', name: 'photo.jpg'}, saved: {word: 'moto'}});
    const words = open();
    void words.start();
    const word = await words.resume(data);
    await settled(words);
    expect(words.words).toEqual([word]);
    expect(only().senses[0].pictures).toHaveLength(1);
  });

  it('a word whose photo is still on the device keeps it, also when only its text was asked for so far', async () => {
    const data = {...await saveAndClose(), id: 'new', session: 'closed'};
    stored.set(data.id, {...data, photo: {pieces: [photo()], type: 'image/jpeg', name: 'photo.jpg'}});
    entries.clear();
    const words = open(); // it looked for waiting words before that window was closed
    const word = await words.resume(data);
    words.setGloss(word, 'fire');
    await settled(words);
    expect(only()).toMatchObject({lexemeForm: {seh: 'moto'}, senses: [{gloss: {en: 'fire'}, pictures: [{}]}]});
  });

  it('a word that was never looked for keeps its topic', async () => {
    search('moto');
    let words = open();
    words.topic = {id: 'topic'} as ISemanticDomain;
    const data = texts(words.begin(undefined, 'moto'));
    searches.clear();
    words = open();
    words.setGloss(await words.resume(data), 'fire');
    await vi.waitFor(() => expect(only()).toMatchObject({senses: [{gloss: {en: 'fire'}, semanticDomains: [{id: 'topic'}]}]}));
  });

  it('a corrected text is saved', async () => {
    const data = await saveAndClose();
    const words = open();
    const word = await words.resume(data);
    words.setWord(word, 'moto moto');
    await word.answer;
    await settled(words);
    expect(only().lexemeForm.seh).toBe('moto moto');
  });

  it('a word that somebody deleted is only added again with a meaning', async () => {
    const data = await saveAndClose();
    entries.clear();
    let words = open();
    let word = await words.resume(data);
    await word.answer;
    expect(words.words).toEqual([]);
    expect(entries.size).toBe(0);

    words = open();
    word = await words.resume(data);
    words.setGloss(word, 'fire');
    await word.answer;
    await settled(words);
    expect(only()).toMatchObject({lexemeForm: {seh: 'moto'}, senses: [{gloss: {en: 'fire'}}]});
    expect(only().id).not.toBe(data.id);
  });
});

describe('on a device with several users', () => {
  it('a word waits for the one who added it', async () => {
    failNext.createEntry = 'before';
    const first = openAndClose('crdt:demo', 'one');
    first.words.addText(undefined, 'kali');
    await settled(first.words);
    first.close();
    const other = open('crdt:demo', 'two');
    await other.start();
    await settled(other);
    expect(other.words).toEqual([]);
    expect(entries.size).toBe(0);
    const again = open('crdt:demo', 'one');
    await again.start();
    await settled(again);
    expect(only().lexemeForm.seh).toBe('kali');
    expect(stored.size).toBe(0);
  });

  it('a word that failed is not saved by somebody else who signs in on the open page', async () => {
    failNext.createEntry = 'before';
    let user = 'one';
    let words!: AddedWords;
    $effect.root(() => void (words = create('crdt:demo', () => user)));
    words.addText(undefined, 'kali');
    await settled(words);
    user = 'two';
    words.retryAll();
    await settled(words);
    expect(entries.size).toBe(0);
    user = 'one';
    words.retryAll();
    await settled(words);
    expect(only().lexemeForm.seh).toBe('kali');
  });

  describe('somebody else signs in on the open page', () => {
    let user = $state<string>();
    let page: WordsByUser;
    const signIn = (name: string) => {
      user = name;
      flushSync();
    };
    beforeEach(() => {
      vi.stubGlobal('navigator', {locks: fakeLocks()});
      user = 'one';
      $effect.root(() => void (page = new WordsByUser(() => create('crdt:demo', () => user))));
      flushSync();
    });
    afterEach(() => vi.unstubAllGlobals());

    it('while a word is recorded: it is kept for the one who said it', async () => {
      const first = page.current;
      await first.start();
      const recording = first.beginRecording('audio/webm');
      recording.add(new Blob(['sound']));
      signIn('two');
      expect(page.current).not.toBe(first);
      await page.current.start();
      recording.end(2000); // the page stopped it
      await settled(first);
      expect(page.current.words).toEqual([]);
      expect(entries.size).toBe(0);
      expect([...stored.values()]).toMatchObject([{user: 'one'}]);

      await new Promise(resolve => setTimeout(resolve, 1200)); // until the first page lets go
      signIn('one');
      await page.current.start();
      await vi.waitFor(() => expect(only().lexemeForm).toHaveProperty('seh-Zxxx-x-audio'));
      await vi.waitFor(() => expect(stored.size).toBe(0));
    });

    it('while a request is on its way: nothing more is sent for the word', async () => {
      let answer!: () => void;
      searches.set('kali', () => new Promise(resolve => (answer = () => resolve([]))));
      const first = page.current;
      await first.start();
      const word = first.begin(undefined, 'kali');
      await vi.waitFor(() => expect(answer).toBeDefined());
      signIn('two');
      answer();
      await word.answer;
      await settled(first);
      expect(entries.size).toBe(0);
      first.retryAll(); // a button pressed in the same moment
      await settled(first);
      expect(entries.size).toBe(0);
      expect([...stored.values()]).toMatchObject([{word: 'kali', user: 'one'}]);
    });

    it('with a word on the way to the bin: it is deleted when its user comes back', async () => {
      const first = page.current;
      await first.start();
      const word = first.addText(undefined, 'kali');
      await settled(first);
      first.remove(word);
      signIn('two');
      first.commitRemoval(); // as the page does when it closes
      await new Promise(resolve => setTimeout(resolve, 1200));
      expect(only().lexemeForm.seh).toBe('kali');
      signIn('one');
      await page.current.start();
      await vi.waitFor(() => expect(entries.size).toBe(0));
    });

    it('with a word on the way to the bin whose search is not answered yet: it is not added when its user comes back', async () => {
      let answer!: () => void;
      searches.set('kali', () => new Promise(resolve => (answer = () => resolve([]))));
      const first = page.current;
      await first.start();
      const word = first.begin(undefined, 'kali');
      await vi.waitFor(() => expect(answer).toBeDefined());
      first.remove(word);
      signIn('two');
      first.commitRemoval();
      await new Promise(resolve => setTimeout(resolve, 20));
      answer();
      await word.answer;
      await new Promise(resolve => setTimeout(resolve, 1200));
      signIn('one');
      await page.current.start();
      await vi.waitFor(() => expect(stored.size).toBe(0));
      expect(entries.size).toBe(0);
    });
  });

  it('the first who signs in on the open page goes on with what is there', () => {
    let user = $state<string>();
    let page!: WordsByUser;
    $effect.root(() => void (page = new WordsByUser(() => create('crdt:demo', () => user))));
    flushSync();
    const before = page.current;
    user = 'one';
    flushSync();
    expect(page.current).toBe(before);
    expect(before.user).toBe('one');
  });

  it('a word from before anybody signed in is saved by who signs in on the open page', async () => {
    failNext.createEntry = 'before';
    let user = $state<string>();
    let words!: AddedWords;
    $effect.root(() => void (words = create('crdt:demo', () => user)));
    words.addText(undefined, 'kali');
    await settled(words);
    user = 'one';
    words.retryAll();
    await settled(words);
    expect(only().lexemeForm.seh).toBe('kali');
  });

  it('a word from before the users were told apart goes to the next one, and stays theirs', async () => {
    stored.set('old', {id: 'old', senseId: 'sense', pictureId: 'picture', project: 'crdt:demo', session: 'before', addedAt: 1, word: 'kali'});
    failNext.createEntry = 'before';
    const words = open('crdt:demo', 'one');
    await words.start();
    await settled(words);
    expect(words.words.map(({text}) => text)).toEqual(['kali']);
    expect(stored.get('old')?.user).toBe('one');
  });
});

describe('when the device is full', () => {
  let told: MockInstance<typeof AppNotification.error>;
  beforeEach(() => {
    told = vi.spyOn(AppNotification, 'error').mockReturnValue(() => {});
    vi.spyOn(console, 'error').mockImplementation(() => {});
  });
  afterEach(() => vi.restoreAllMocks());
  /** Windows of the tests before may still say something else */
  const messages = () => told.mock.calls.map(([message]) => message).filter(message => message.includes('no room'));

  it('a word that is not saved either is named', async () => {
    vi.spyOn(store, 'put').mockRejectedValue(new DOMException('full', 'QuotaExceededError'));
    failNext.createEntry = 'before';
    const words = open();
    words.addText(undefined, 'mwezi');
    await settled(words);
    await vi.waitFor(() => expect(messages()).toHaveLength(1));
    expect(messages()[0]).toContain('mwezi');
  });

  it.each([['Recorded word', (words: AddedWords) => void record(words)], ['Photo without a word', (words: AddedWords) => void words.addPhoto(photo())]])('one without text is called %s', async (name, add) => {
    vi.spyOn(store, 'put').mockRejectedValue(new DOMException('full', 'QuotaExceededError'));
    failNext.createEntry = 'before';
    const words = open();
    add(words);
    await settled(words);
    await vi.waitFor(() => expect(messages()).toHaveLength(1));
    expect(messages()[0]).toContain(`"${name}" is not saved`);
  });

  it('nothing is said about a word that is saved', async () => {
    vi.spyOn(store, 'put').mockRejectedValue(new DOMException('full', 'QuotaExceededError'));
    const words = open();
    words.addText(undefined, 'kali');
    await settled(words);
    expect(only().lexemeForm.seh).toBe('kali');
    expect(messages()).toEqual([]);
  });

  it('nor about one that the device keeps', async () => {
    failNext.createEntry = 'before';
    const words = open();
    words.addText(undefined, 'kali');
    await settled(words);
    expect(words.words[0].status).toBe('failed');
    expect(messages()).toEqual([]);
  });
});
