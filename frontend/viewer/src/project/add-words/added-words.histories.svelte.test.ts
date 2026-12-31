import type {IEntry, IMiniLcmJsInvokable, IPicture} from '$lib/dotnet-types';
import {ConnectionLostError} from '$lib/services/backend-connection';
import {mergeEdit, same} from '$lib/entry-editor/merge-edit';
import {AppNotification} from '$lib/notifications/notifications';
import {SaveHandler} from '$lib/services/save-event-service.svelte';
import {defaultSense} from '$lib/utils';
import {flushSync} from 'svelte';
import {beforeEach, expect, it, vi} from 'vitest';
import {AddedWords, type AddedWord} from './added-words.svelte';
import {isOnlyPhoto, isSaved, type StoredWord, type WordStore} from './word-store';

/**
 * Whole histories at random: one person adds words here while another edits the same ones in the dictionary, and the
 * backend freezes or is killed. Every text is unique, so at the end each one can be looked for.
 */
const HISTORIES = 400;
const STEPS = 25;
const [WORD, GLOSS, SOUND] = ['seh', 'en', 'seh-Zxxx-x-audio'];

/** Mulberry32 */
function randomFrom(seed: number) {
  return () => {
    seed = seed + 0x6D2B79F5 | 0;
    let t = Math.imul(seed ^ seed >>> 15, 1 | seed);
    t = t + Math.imul(t ^ t >>> 7, 61 | t) ^ t;
    return ((t ^ t >>> 14) >>> 0) / 4294967296;
  };
}

/** What one card should have in the dictionary at the end. A part is taken out when the other person replaces or deletes it. */
interface Card {
  added: AddedWord;
  word?: string;
  gloss?: string;
  sound?: string;
  photo?: string;
  binned?: boolean;
}

interface Window {
  words: AddedWords;
  end: () => void;
  isOpen: boolean;
}

class History {
  readonly log: string[] = [];
  readonly #random: () => number;
  #count = 0;
  readonly #entries = new Map<string, IEntry>();
  readonly #mergedInto = new Map<string, string>();
  readonly #stored = new Map<string, StoredWord>();
  #isFrozen = false;
  /** Requests that got no answer yet */
  #waiting: {go: () => void; kill: () => void}[] = [];
  #window!: Window;
  #readNow: IEntry | undefined;
  #cards: Card[] = [];
  /** Of a word list */
  readonly #lines: string[] = [];
  readonly #theirs = new Set<string>();

  constructor(seed: number) {
    this.#random = randomFrom(seed);
    this.#open();
  }

  #open() {
    const window = {isOpen: true} as Window;
    // Nothing that a closed app still does reaches the backend or the device
    const unlessClosed = <T>(action: () => Promise<T>) => window.isOpen ? action() : new Promise<T>(() => {});
    const call = <T>(action: () => T) => unlessClosed(() => new Promise<T>((resolve, reject) => {
      const go = () => {
        try {
          resolve(structuredClone(action()));
        } catch (error) {
          reject(error instanceof Error ? error : new Error());
        }
      };
      // The backend may have done it all the same
      const kill = () => {
        if (this.#chance(.5)) go();
        reject(new ConnectionLostError());
      };
      if (this.#isFrozen) this.#waiting.push({go, kill});
      else go();
    }));
    const api = {
      getEntry: (id: string) => call(() => {
        if (this.#chance(.4)) void this.#theyChangeSoon(id);
        return this.#entries.get(id);
      }),
      getMergedInto: (id: string) => call(() => this.#mergedInto.get(id)),
      createEntry: (entry: IEntry) => call(() => {
        if (this.#entries.has(entry.id)) throw new Error('exists');
        this.#entries.set(entry.id, structuredClone(entry));
      }),
      updateEntry: (before: IEntry, after: IEntry) => call(() => this.#update(before, after)),
      updateEntryIfUnchanged: (before: IEntry, after: IEntry) => call(() => {
        const current = this.#entries.get(after.id);
        if (current && mergeEdit(before, after, current).conflicts.some(({deleted}) => !deleted)) return null;
        this.#update(before, after);
        return this.#entries.get(after.id);
      }),
      createPicture: (entryId: string, senseId: string, picture: IPicture) => call(() => {
        const sense = this.#entries.get(entryId)?.senses.find(({id}) => id === senseId);
        if (!sense) throw new Error('no such meaning');
        if (!sense.pictures.some(({id}) => id === picture.id)) sense.pictures.push(structuredClone(picture));
      }),
      deleteEntryIfUnchanged: (seen: IEntry) => call(() => {
        if (!same(seen, this.#entries.get(seen.id) ?? seen)) return false;
        this.#entries.delete(seen.id);
        return true;
      }),
      saveFile: async (file: Blob) => {
        const mediaUri = await file.text();
        return call(() => ({result: 'SavedLocally', mediaUri}));
      },
    } as unknown as IMiniLcmJsInvokable;
    const store: WordStore = {
      all: () => unlessClosed(() => Promise.resolve([...this.#stored.values()].map(word => ({...word})))),
      put: (word) => unlessClosed(() => Promise.resolve(void this.#stored.set(word.id, copyOf(word)))),
      delete: (id) => unlessClosed(() => Promise.resolve(void this.#stored.delete(id))),
    };
    window.end = $effect.root(() => {
      window.words = new AddedWords({
        api: () => api,
        find: () => Promise.resolve([]),
        project: 'crdt:demo',
        languages: () => ({word: WORD, gloss: GLOSS, recording: SOUND}),
        languagesReady: () => Promise.resolve(),
        store,
        saveHandler: new SaveHandler(),
        toFlac: file => Promise.resolve(file),
      });
    });
    flushSync();
    this.#window = window;
  }

  /** Like the backend: only what the edit changed */
  #update(before: IEntry, after: IEntry) {
    const entry = this.#entries.get(after.id);
    if (!entry) throw new Error('no such word');
    const change = (target: Record<string, string>, old: Record<string, string>, edited: Record<string, string>) => {
      for (const key of Object.keys(edited)) if (old[key] !== edited[key]) target[key] = edited[key];
    };
    change(entry.lexemeForm, before.lexemeForm, after.lexemeForm);
    for (const sense of after.senses) {
      const old = before.senses.find(({id}) => id === sense.id);
      if (!old) {
        entry.senses.push(structuredClone(sense));
        continue;
      }
      const target = entry.senses.find(({id}) => id === sense.id);
      if (target) change(target.gloss, old.gloss, sense.gloss);
    }
  }

  #chance(probability: number) {
    return this.#random() < probability;
  }

  #pick<T>(items: T[]): T | undefined {
    return items[Math.floor(this.#random() * items.length)];
  }

  #text(prefix: string) {
    return `${prefix}${++this.#count}`;
  }

  async step() {
    const [name, action] = this.#pick(Object.entries(this.#steps))!;
    const what = await action();
    if (what !== false) this.log.push(`${name} ${what ?? ''}`);
    // The answers arrive at any moment in between
    for (let i = this.#random() * 40; i > 0; i--) await this.#wait();
    if (this.#chance(.3)) await this.#pause();
  }

  #wait() {
    return Promise.resolve();
  }

  readonly #steps: Record<string, () => string | false | void | Promise<string | false | void>> = {
    photo: () => {
      const photo = this.#text('photo');
      this.#gets(this.#window.words.addPhoto(new File([photo], photo), this.#window.words.prompt), {photo});
      return photo;
    },
    sound: () => {
      const recording = this.#window.words.beginRecording('audio/webm');
      const sound = this.#text('sound');
      recording.add(new Blob([sound]));
      const added = recording.end(1000)!;
      this.#gets(added, {sound});
      return sound;
    },
    word: () => {
      const word = this.#text('word');
      this.#gets(this.#window.words.addText(this.#window.words.prompt, word), {word});
      return word;
    },
    gloss: () => {
      const {current} = this.#window.words;
      if (!current || current.data.gloss) return false;
      const gloss = this.#text('gloss');
      this.#window.words.setGloss(current, gloss);
      this.#gets(current, {gloss});
      return gloss;
    },
    correct: () => {
      const {current} = this.#window.words;
      if (!current?.data.word) return false;
      const word = this.#text('word');
      this.#window.words.setWord(current, word);
      this.#gets(current, {word});
      return word;
    },
    line: () => {
      if (this.#chance(.3)) return this.#window.words.ask(undefined);
      const gloss = this.#chance(.6) && this.#pick(this.#lines) || this.#text('line');
      if (!this.#lines.includes(gloss)) this.#lines.push(gloss);
      this.#window.words.ask({gloss, language: GLOSS});
      return gloss;
    },
    done: () => void (this.#window.words.current = undefined),
    bin: () => {
      const added = this.#pick(this.#window.words.words);
      if (!added) return false;
      this.#window.words.remove(added);
      const card = this.#cardOf(added);
      if (card) card.binned = true;
      return added.text ?? added.data.photo?.name ?? added.id;
    },
    'put back': () => {
      const {removed} = this.#window.words;
      if (!removed) return false;
      this.#window.words.putBack();
      const card = this.#cardOf(removed);
      if (card) card.binned = false;
    },
    'they write the word': () => this.#theyChange(entry => this.#replace(entry.lexemeForm, WORD, 'their-word')),
    'they write the meaning': () => this.#theyChange(entry => {
      if (!entry.senses.length) entry.senses.push({...defaultSense(entry.id), id: this.#text('sense')});
      return this.#replace(this.#pick(entry.senses)!.gloss, GLOSS, 'their-gloss');
    }),
    'they record': () => this.#theyChange(entry => this.#replace(entry.lexemeForm, SOUND, 'their-sound')),
    'they add a meaning': () => this.#theyChange((entry) => {
      const gloss: Record<string, string> = {};
      entry.senses.push({...defaultSense(entry.id), id: this.#text('sense'), gloss});
      return this.#replace(gloss, GLOSS, 'their-gloss');
    }),
    'they delete': () => this.#chance(.7) ? false : this.#theyChange((entry) => {
      this.#entries.delete(entry.id);
      textsOf(entry).forEach(text => this.#gone(text));
      return textsOf(entry).join();
    }),
    'they merge': () => this.#theyChange((entry) => {
      const other = this.#pick([...this.#entries.values()].filter(({id}) => id !== entry.id));
      if (!other) return false;
      for (const key of [WORD, SOUND]) {
        if (entry.lexemeForm[key] && !other.lexemeForm[key]) other.lexemeForm[key] = entry.lexemeForm[key];
        else if (entry.lexemeForm[key]) this.#gone(entry.lexemeForm[key]);
      }
      other.senses.push(...entry.senses.map(sense => ({...sense, entryId: other.id})));
      this.#entries.delete(entry.id);
      this.#mergedInto.set(entry.id, other.id);
      // Its word and meaning are where they put them
      for (const card of this.#cards) if (card.added.id === entry.id) card.word = undefined;
      return `${textsOf(entry).join()} into ${textsOf(other).join()}`;
    }),
    freeze: () => void (this.#isFrozen = true),
    wake: () => this.#wake(),
    kill: async () => {
      this.#isFrozen = false;
      this.#waiting.splice(0).forEach(({kill}) => kill());
      await this.#pause();
      this.#window.words.retryAll();
    },
    'close and open the app': async () => {
      if (this.#chance(.5)) return false;
      this.#window.isOpen = false;
      this.#isFrozen = false;
      this.#waiting.splice(0).forEach(({kill}) => kill());
      this.#window.end();
      // Closing the app keeps a word that wasn't deleted yet
      this.#cards = this.#cards.filter(({binned}) => !binned);
      this.#open();
      await this.#window.words.start();
      for (const card of this.#cards) {
        card.added = this.#window.words.words.find(({id}) => id === card.added.id) ?? this.#window.words.words.find(({data}) => data.word && data.word === card.word
          || data.gloss && data.gloss === card.gloss || data.photo && data.photo.name === card.photo) ?? card.added;
      }
    },
  };

  #cardOf(added: AddedWord) {
    return this.#cards.find(card => card.added === added);
  }

  #gets(added: AddedWord, part: Partial<Card>) {
    const card = this.#cardOf(added);
    if (card) Object.assign(card, part);
    else this.#cards.push({added, gloss: added.data.gloss, ...part});
  }

  /** At any moment, also between the last look of a page and its save, or while the backend lets it wait */
  #theyChange(change: (entry: IEntry) => string | false) {
    const entry = this.#readNow ?? this.#pick([...this.#entries.values()]);
    return entry ? change(entry) : false;
  }

  /** The word that was just read, before something from here can be saved in it */
  async #theyChangeSoon(id: string) {
    for (let i = this.#random() * 12; i > 0; i--) await this.#wait();
    const [name, action] = this.#pick(Object.entries(this.#steps).filter(([name]) => name.startsWith('they')))!;
    this.#readNow = this.#entries.get(id);
    const what = this.#readNow && action();
    this.#readNow = undefined;
    if (typeof what === 'string') this.log.push(`${name} at once: ${what}`);
  }

  #replace(texts: Record<string, string>, language: string, prefix: string) {
    const old = texts[language];
    if (old) this.#gone(old);
    texts[language] = this.#text(prefix);
    this.#theirs.add(texts[language]);
    return `${old ?? ''} -> ${texts[language]}`;
  }

  /** The other person replaced or deleted it, knowing it */
  #gone(text: string) {
    this.#theirs.delete(text);
    for (const card of this.#cards) {
      for (const part of ['word', 'gloss', 'sound', 'photo'] as const) if (card[part] === text) card[part] = undefined;
    }
  }

  #pause() {
    return new Promise(resolve => setTimeout(resolve));
  }

  #wake() {
    this.#isFrozen = false;
    this.#waiting.splice(0).forEach(({go}) => go());
  }

  /** What is wrong once everything is saved */
  async end(): Promise<string[]> {
    this.#wake();
    this.#window.words.commitRemoval();
    for (let i = 0; i < 5; i++) {
      await this.#pause();
      this.#window.words.retryAll();
    }
    this.#window.isOpen = false;
    this.#window.end();
    const all = [...this.#entries.values()].flatMap(textsOf);
    // To copy, because somebody deleted the word
    const told = vi.mocked(AppNotification).error.mock.calls.flatMap(([, texts]) => texts!.split('\n'));
    const problems = [...this.#theirs].filter(text => !all.includes(text)).map(text => `${text} of the other person is lost`);
    for (const card of this.#cards) {
      const parts = [card.word, card.gloss, card.sound, card.photo].filter(text => !!text) as string[];
      // It is on the list again if it couldn't be deleted
      if (card.binned && !this.#window.words.words.includes(card.added)) {
        const left = [...this.#entries.values()].filter(entry => textsOf(entry).length && textsOf(entry).every(text => parts.includes(text)));
        problems.push(...left.map(entry => `${textsOf(entry).join()} was taken off and is still there`));
        continue;
      }
      problems.push(...parts.filter(text => !all.includes(text) && !told.includes(text)).map(text => `${text} is lost`));
      const others = !card.word ? [] : [...this.#entries.values()].filter(({lexemeForm}) => lexemeForm[WORD] === card.word);
      // Twice only if one of them has something that isn't from here
      if (others.length > 1 && others.every(entry => textsOf(entry).every(text => parts.includes(text)))) problems.push(`${card.word} is there twice`);
      if (card.word && !told.includes(card.word) && card.gloss && all.includes(card.gloss) && !others.some(entry => textsOf(entry).includes(card.gloss!))) problems.push(`${card.gloss} is not the meaning of ${card.word}`);
    }
    if ([...this.#stored.values()].some(word => !isOnlyPhoto(word) || !isSaved(word))) problems.push('something still waits on the device');
    return problems;
  }
}

function copyOf(word: StoredWord): StoredWord {
  const {recording, photo, ...rest} = word;
  return {...structuredClone(rest), recording: recording && {...recording}, photo: photo && {...photo}};
}

function textsOf({lexemeForm, senses}: IEntry): string[] {
  return [...Object.values(lexemeForm), ...senses.flatMap(({gloss, pictures}) => [...Object.values(gloss), ...pictures.map(({mediaUri}) => mediaUri)])];
}

beforeEach(() => {
  vi.spyOn(AppNotification, 'error');
  vi.spyOn(console, 'warn').mockImplementation(() => {});
  URL.createObjectURL = () => 'blob:test';
  URL.revokeObjectURL = () => {};
});

it('two people, a frozen and a killed backend: no word, meaning, sound or photo is lost', async () => {
  for (let seed = 1; seed <= HISTORIES; seed++) {
    const history = new History(seed);
    for (let i = 0; i < STEPS; i++) await history.step();
    expect(await history.end(), `history ${seed}:\n${history.log.join('\n')}`).toEqual([]);
  }
}, 60_000);
