import {AsyncLocalStorage} from 'node:async_hooks';
import type {IEntry, IMiniLcmJsInvokable, IPicture} from '$lib/dotnet-types';
import {ConnectionLostError} from '$lib/services/backend-connection';
import {SaveHandler} from '$lib/services/save-event-service.svelte';
import {flushSync} from 'svelte';
import {afterEach, beforeEach, expect, it, vi} from 'vitest';
import {AddedWords, WordsByUser, type AddedWord} from './added-words.svelte';
import {isOnlyPhoto, isSaved, type StoredWord, type WordStore} from './word-store';

/**
 * Whole histories at random, of a word list that is worked through in many visits: windows are reloaded, killed and
 * left, the connection breaks, the list is closed or replaced, and people share the device. Nobody else edits.
 */
const HISTORIES = 300;
const STEPS = 30;
const [WORD, GLOSS, SOUND] = ['seh', 'en', 'seh-Zxxx-x-audio'];
const WHILE_SAYING = ['end saying it', 'freeze', 'go on', 'lose the connection', 'reload the page', 'kill the app', 'open another window', 'somebody else signs in'];
const LISTS = [['water', 'fire', 'stone'], ['fire', 'moon']];

/** What one line got, by one person */
interface Card {
  user: string;
  line?: string;
  parts: string[];
  binned?: boolean;
}

interface Window {
  user: string;
  readonly words: AddedWords;
  leave: () => void;
  /** Then it looks for what other windows left */
  focus: () => void;
  isAlive: boolean;
  isSettled: boolean;
  /** Ends the recording that is going on. Nothing else can be pressed meanwhile. */
  endSaying?: () => void;
  sound?: string;
}

/** Whose code runs, so that a killed window does nothing more and loses its locks */
const running = new AsyncLocalStorage<Window>();

class Locks {
  #queue: {name: string; owner?: Window; grant: () => void}[] = [];

  request = (name: string, options: LockOptions | LockGrantedCallback<unknown>, callback = options as LockGrantedCallback<unknown>) => {
    const owner = running.getStore();
    if (owner && !owner.isAlive) return new Promise(() => {});
    const {ifAvailable, signal} = typeof options === 'object' ? options : {};
    if (ifAvailable && this.#queue.some(lock => lock.name === name)) return Promise.resolve(callback(null));
    if (signal?.aborted) return Promise.reject(new Error('aborted'));
    return new Promise((resolve, reject) => {
      const lock = {name, owner, grant: () => {
        lock.isHeld = true;
        void Promise.resolve(callback({name, mode: 'exclusive'})).then(resolve, reject).finally(() => this.#release(lock));
      }, isHeld: false};
      signal?.addEventListener('abort', () => {
        if (lock.isHeld) return;
        this.#release(lock);
        reject(new Error('aborted'));
      });
      this.#queue.push(lock);
      if (this.#queue.find(other => other.name === name) === lock) lock.grant();
    });
  };

  #release(...locks: {name: string}[]) {
    const wasFirst = locks.filter(lock => this.#queue.find(({name}) => name === lock.name) === lock);
    this.#queue = this.#queue.filter(lock => !locks.includes(lock));
    for (const {name} of wasFirst) this.#queue.find(lock => lock.name === name)?.grant();
  }

  areAllOf(owner: Window) {
    return this.#queue.every(lock => lock.owner === owner);
  }

  releaseAll(owner: Window) {
    this.#release(...this.#queue.filter(lock => lock.owner === owner));
  }
}

class History {
  readonly log: string[] = [];
  readonly #entries = new Map<string, IEntry>();
  readonly #stored = new Map<string, StoredWord>();
  readonly #locks = new Locks();
  readonly #cards: Card[] = [];
  #windows: Window[] = [];
  /** Not shown any more, but maybe still saving */
  #left: Window[] = [];
  #focused?: Window;
  #isFrozen = false;
  #isLost = false;
  #waiting: {window: Window; go: () => void; lose: () => void}[] = [];
  #list = LISTS[0];
  readonly #sounds = new WeakMap<Blob, string>();
  #count = 0;
  #seed: number;
  readonly problems: string[] = [];

  constructor(seed: number) {
    this.#seed = seed;
    vi.stubGlobal('navigator', {locks: this.#locks});
  }

  /** Mulberry32 */
  #random(): number {
    this.#seed = this.#seed + 0x6D2B79F5 | 0;
    let t = Math.imul(this.#seed ^ this.#seed >>> 15, 1 | this.#seed);
    t = t + Math.imul(t ^ t >>> 7, 61 | t) ^ t;
    return ((t ^ t >>> 14) >>> 0) / 4294967296;
  }

  #chance(probability: number) {
    return this.#random() < probability;
  }

  #pick<T>(items: T[]): T {
    return items[Math.floor(this.#random() * items.length)];
  }

  #text(prefix: string) {
    return `${prefix}${++this.#count}`;
  }

  #open(user: string): Window {
    let signedIn = $state(user);
    let page!: WordsByUser;
    const window = {
      get user() { return signedIn; },
      set user(other) { signedIn = other; },
      get words() { return page.current; },
      isAlive: true,
    } as Window;
    const mine = (entry: IEntry) => this.#checkWhoSends(window, [...Object.values(entry.lexemeForm), ...entry.senses.flatMap(({pictures}) => pictures.map(({mediaUri}) => mediaUri))]);
    const whileAlive = <T>(action: () => T) => window.isAlive
      ? Promise.resolve(action()).then(result => window.isAlive ? result : new Promise<T>(() => {})) : new Promise<T>(() => {});
    const call = <T>(action: () => T) => !window.isAlive ? new Promise<T>(() => {}) : new Promise<T>((resolve, reject) => {
      const go = () => {
        try {
          resolve(structuredClone(action()));
        } catch (error) {
          reject(error instanceof Error ? error : new Error());
        }
      };
      // The backend may have done it all the same
      const lose = () => {
        if (this.#chance(.5)) go();
        reject(new ConnectionLostError());
      };
      if (this.#isLost) reject(new ConnectionLostError());
      else if (this.#isFrozen) this.#waiting.push({window, go, lose});
      else go();
    });
    const change = (id: string) => {
      const entry = this.#entries.get(id);
      if (!entry) throw new Error('no such word');
      return entry;
    };
    const api = {
      getEntry: (id: string) => call(() => this.#entries.get(id)),
      getMergedInto: () => call(() => undefined),
      createEntry: (entry: IEntry) => mine(entry) && call(() => {
        if (this.#entries.has(entry.id)) throw new Error('exists');
        this.#entries.set(entry.id, structuredClone(entry));
      }),
      updateEntryIfUnchanged: (before: IEntry, after: IEntry) => mine(after) && call(() => {
        if (JSON.stringify(change(after.id)) !== JSON.stringify(before)) return null;
        this.#entries.set(after.id, structuredClone(after));
        return after;
      }),
      createPicture: (entryId: string, senseId: string, picture: IPicture) => call(() => void change(entryId).senses.find(({id}) => id === senseId)!.pictures.push(picture)),
      deleteEntryIfUnchanged: (seen: IEntry) => mine(seen) && call(() => {
        this.#entries.delete(seen.id);
        return true;
      }),
      saveFile: async (file: Blob) => {
        const mediaUri = await file.text();
        return call(() => ({result: 'SavedLocally', mediaUri}));
      },
    } as unknown as IMiniLcmJsInvokable;
    const store: WordStore = {
      all: () => whileAlive(() => [...this.#stored.values()].map(copyOf)),
      put: word => whileAlive(() => void this.#stored.set(word.id, copyOf(word))),
      delete: id => whileAlive(() => void this.#stored.delete(id)),
    };
    this.#listening(window, () => {
      window.leave = $effect.root(() => {
        page = new WordsByUser(() => new AddedWords({
          api: () => api,
          find: text => call(() => [...this.#entries.values()].filter(({lexemeForm}) => lexemeForm[WORD] === text)),
          project: 'crdt:demo',
          user: () => window.user,
          languages: () => ({word: WORD, gloss: GLOSS, recording: SOUND}),
          languagesReady: () => Promise.resolve(),
          store,
          saveHandler: new SaveHandler(),
          toFlac: file => Promise.resolve(file),
        }));
      });
    });
    this.#windows.push(window);
    return window;
  }

  /** The page starts, for the first time or for another user */
  #listening(window: Window, start: () => void) {
    const listen = vi.spyOn(globalThis.window, 'addEventListener');
    this.#in(window, () => {
      start();
      flushSync();
      if (this.#chance(.7)) this.#ask(window, this.#pick(this.#list));
      void window.words.start();
    });
    const onFocus = listen.mock.calls.find(([type]) => type === 'focus')![1] as (event: Event) => void;
    window.focus = () => this.#in(window, () => onFocus.call(globalThis.window, new Event('focus')));
    listen.mockRestore();
  }

  /** The dictionary takes a change for one by who is signed in */
  #checkWhoSends({user}: Window, parts: string[]): true {
    const card = this.#cards.find(card => card.parts.some(part => parts.includes(part)));
    if (card && card.user !== user) this.problems.push(`${parts.join()} of ${card.user} was sent by ${user}`);
    return true;
  }

  #in<T>(window: Window, action: () => T): T {
    return running.run(window, action);
  }

  #ask(window: Window, gloss?: string) {
    this.#in(window, () => window.words.ask(gloss ? {gloss, language: GLOSS} : undefined));
  }

  #kill(window: Window) {
    window.isAlive = false;
    this.#waiting = this.#waiting.filter((waiting) => {
      if (waiting.window === window && this.#chance(.5)) waiting.go();
      return waiting.window !== window;
    });
    this.#locks.releaseAll(window);
    if (this.#windows.includes(window)) this.#in(window, window.leave); // only its listeners, as it can't do anything any more
    this.#windows = this.#windows.filter(other => other !== window);
  }

  #killAll() {
    [...this.#windows, ...this.#left.splice(0)].forEach(window => this.#kill(window));
  }

  async step() {
    if (!this.#windows.length) this.#open(this.#pick(['one', 'two']));
    const window = this.#pick(this.#windows);
    if (window !== this.#focused) {
      window.focus();
      window.isSettled = false;
    }
    this.#focused = window;
    const [name, action] = this.#pick(Object.entries(this.#steps).filter(([name]) => !window.endSaying || WHILE_SAYING.includes(name)));
    const what = this.#in(window, () => action(window));
    if (what !== false) this.log.push(`${window.user} ${window.words.session.slice(0, 4)}: ${name} ${what ?? ''}`);
    for (const other of this.#windows) other.isSettled = false;
    if (this.#chance(.5)) await vi.advanceTimersByTimeAsync(this.#random() * 300);
    else for (let i = this.#random() * 40; i > 0; i--) await Promise.resolve();
    this.#checkSaid();
    if (this.#chance(.4)) await this.#settle();
    this.#checkSaid();
  }

  /** What is being said is on the device until the word with it is saved, whatever happens to the word meanwhile */
  #checkSaid() {
    const kept = [...this.#stored.values()].map(({recording}) => recording && this.#sounds.get(recording.pieces[0]));
    for (const {sound} of this.#windows) if (sound && !kept.includes(sound)) this.problems.push(`${sound} is not on the device while it is said`);
  }

  async #settle() {
    await vi.advanceTimersByTimeAsync(3000);
    if (!this.#isFrozen && !this.#isLost) for (const window of this.#windows) window.isSettled = true;
  }

  readonly #steps: Record<string, (window: Window) => string | false | void> = {
    photo: (window) => {
      const {words} = window;
      const photo = this.#text('photo');
      return this.#gets(window, photo, () => words.addPhoto(new File([photo], photo), words.prompt));
    },
    'say a word': (window) => {
      const {words} = window;
      const sound = this.#text('sound');
      return this.#gets(window, sound, () => {
        const recording = words.beginRecording('audio/webm');
        recording.add(this.#pieceOf(sound));
        return recording.end(1000)!;
      });
    },
    'begin to say a word': (window) => {
      if (window.words.current?.data.recording) return false;
      const sound = window.sound = this.#text('sound');
      return this.#gets(window, sound, () => {
        const recording = window.words.beginRecording('audio/webm');
        recording.add(this.#pieceOf(sound));
        window.endSaying = () => {
          window.endSaying = window.sound = undefined;
          recording.end(1000);
        };
        return {data: [...this.#stored.values()].find(({recording}) => recording && this.#sounds.get(recording.pieces[0]) === sound)!};
      });
    },
    'end saying it': ({endSaying}) => endSaying ? endSaying() : false,
    'a slip of the finger': ({words}) => {
      if (words.removed) return false; // the card is empty after it
      const recording = words.beginRecording('audio/webm');
      recording.add(this.#pieceOf(this.#text('slip')));
      recording.end(100);
    },
    'killed while a word is said': (window) => {
      if (window.words.current?.data.recording) return false;
      const sound = this.#text('sound');
      const what = this.#gets(window, sound, () => {
        window.words.beginRecording('audio/webm').add(this.#pieceOf(sound));
        return {data: [...this.#stored.values()].find(({recording}) => recording && this.#sounds.get(recording.pieces[0]) === sound)!};
      });
      this.#kill(window);
      this.#open(window.user);
      return what;
    },
    'type a word': (window) => {
      const {words} = window;
      const word = this.#text('word');
      return this.#gets(window, word, () => {
        const added = words.begin(words.prompt, word);
        words.setGloss(added, '');
        return added;
      });
    },
    'type a word, but no meaning yet': (window) => {
      const {words} = window;
      const word = this.#text('word');
      return this.#gets(window, word, () => words.begin(words.prompt, word));
    },
    'correct the word': ({words}) => {
      const {current} = words;
      if (!current?.data.word) return false;
      const old = current.data.word;
      const word = this.#text('word');
      const card = this.#cards.find(({parts}) => parts.includes(old))!;
      words.change(current, word);
      card.parts = card.parts.map(part => part === old ? word : part);
      return `${old} -> ${word}`;
    },
    line: (window) => {
      const line = this.#pick(this.#list);
      this.#ask(window, line);
      return line;
    },
    'the next line': window => (this.#ask(window, this.#pick(this.#list)), window.words.prompt?.gloss),
    'close the list': window => this.#ask(window),
    'replace the list': (window) => {
      this.#list = this.#pick(LISTS);
      this.#ask(window, this.#list[0]);
      return this.#list[0];
    },
    bin: ({words}) => {
      const added = this.#pick(words.words);
      if (!added) return false;
      const card = this.#cardOf(added);
      words.remove(added);
      if (card) card.binned = true;
      return card?.parts.join();
    },
    'put back': ({words}) => {
      const {removed} = words;
      if (!removed) return false;
      words.putBack();
      const card = this.#cardOf(removed);
      if (card) card.binned = undefined;
      return card?.parts.join();
    },
    freeze: () => void (this.#isFrozen = true),
    'go on': () => {
      this.#isFrozen = this.#isLost = false;
      this.#waiting.splice(0).forEach(({go}) => go());
      this.#retry();
    },
    'lose the connection': () => {
      this.#isLost = true;
      this.#isFrozen = false;
      this.#waiting.splice(0).forEach(({lose}) => lose());
    },
    'reload the page': (window) => {
      this.#kill(window);
      this.#open(window.user);
    },
    'kill the app': (window) => {
      if (this.#chance(.5)) return false;
      this.#killAll();
      this.#open(window.user);
    },
    'leave the project': (window) => {
      // The page goes on, and so does what it still saves
      window.leave();
      this.#windows = this.#windows.filter(other => other !== window);
      this.#left.push(window);
    },
    'leave while a word is said': (window) => {
      if (window.words.current?.data.recording) return false;
      const sound = this.#text('sound');
      let end!: () => void;
      const what = this.#gets(window, sound, () => {
        const recording = window.words.beginRecording('audio/webm');
        recording.add(this.#pieceOf(sound));
        end = () => void recording.end(1000);
        return {data: [...this.#stored.values()].find(({recording}) => recording && this.#sounds.get(recording.pieces[0]) === sound)!};
      });
      window.leave();
      setTimeout(() => window.isAlive && this.#in(window, end), 100);
      this.#windows = this.#windows.filter(other => other !== window);
      this.#left.push(window);
      return what;
    },
    'open another window': () => this.#windows.length < 2 && void this.#open(this.#windows[0].user),
    'somebody else signs in': (window) => {
      const other = window.user === 'one' ? 'two' : 'one';
      this.#focused = undefined;
      if (this.#chance(.3)) {
        const before = window.words;
        this.#listening(window, () => (window.user = other));
        // The page of the one before closes
        window.endSaying?.();
        before.commitRemoval();
        return `${other}, on the open page`;
      }
      this.#kill(window);
      this.#open(other);
      return other;
    },
  };

  #retry() {
    for (const window of this.#windows) this.#in(window, () => window.words.retryAll());
  }

  #pieceOf(sound: string): Blob {
    const piece = new Blob([sound]);
    this.#sounds.set(piece, sound);
    return piece;
  }

  /** What is on the page for this word */
  #partsOf({data: {word, recording, photo}}: Pick<AddedWord, 'data'>): (string | undefined)[] {
    return [word, recording && this.#sounds.get(recording.pieces[0]), photo?.name].filter(part => part);
  }

  #cardOf(added: AddedWord): Card | undefined {
    const shown = this.#partsOf(added);
    return this.#cards.find(({parts}) => parts.some(part => shown.includes(part)));
  }

  #gets(window: Window, part: string, add: () => Pick<AddedWord, 'data'>) {
    const {words, user, isSettled} = window;
    const line = words.prompt?.gloss;
    const isAfterBin = !!words.removed; // the card is empty then
    words.commitRemoval();
    const waiting = this.#cards.filter(card => card.user === user && card.line === line && !card.binned && card.parts.every(text => text.startsWith('photo')));
    const {current} = words;
    const others = this.#partsOf(add()).filter(text => text !== part);
    const card = this.#cards.find(({parts}) => parts.some(text => others.includes(text)));
    if (!card) this.#cards.push({user, line, parts: [part]});
    else {
      if (card.line !== line && line) this.problems.push(`${part} for ${line} went to ${card.parts.join()} for ${card.line}`);
      if (card.user !== user) this.problems.push(`${part} of ${user} went to ${card.parts.join()} of ${card.user}`);
      card.parts.push(part);
    }
    // Another window, or the page of a project that was just left, can still have the photo
    if (!card && !part.startsWith('photo') && line && isSettled && !isAfterBin && !current && waiting.length && this.#locks.areAllOf(window)) this.problems.push(`${part} left ${waiting[0].parts.join()} alone`);
    return `${part}${card ? ` with ${others.join()}` : ''} for ${line}`;
  }

  /** Everybody opens the project once more. Then the dictionary has each card once, and nothing else. */
  async end(): Promise<string[]> {
    for (const window of this.#windows) this.#in(window, () => window.endSaying?.());
    this.#isFrozen = this.#isLost = false;
    this.#waiting.splice(0).forEach(({go}) => go());
    this.#retry();
    for (const user of ['one', 'two', 'one', 'two']) {
      await this.#settle();
      this.#killAll();
      this.#open(user);
    }
    await this.#settle();
    this.#killAll();
    vi.clearAllTimers(); // a killed window waits for ever
    const is = [...this.#entries.values()].map(entry => describe(entry)).sort();
    const shouldBe = this.#cards.filter(({binned}) => !binned).map(({line, parts}) => `${line ?? ''}: ${[...parts].sort().join()}`).sort();
    this.problems.push(...is.filter(entry => !shouldBe.includes(entry)).map(entry => `not expected: ${entry}`));
    this.problems.push(...shouldBe.filter(card => !is.includes(card)).map(card => `missing: ${card}`));
    if (new Set(is).size < is.length) this.problems.push('something is there twice');
    if ([...this.#stored.values()].some(word => !isOnlyPhoto(word) || !isSaved(word))) this.problems.push('something still waits on the device');
    return this.problems;
  }
}

function describe({lexemeForm, senses}: IEntry): string {
  const glosses = senses.flatMap(({gloss}) => Object.values(gloss));
  return `${glosses.join()}: ${[...Object.values(lexemeForm), ...senses.flatMap(({pictures}) => pictures.map(({mediaUri}) => mediaUri))].sort().join()}`;
}

function copyOf({recording, photo, ...rest}: StoredWord): StoredWord {
  const copy = (file: StoredWord['photo']) => file && {...file, pieces: [...file.pieces]};
  return {...structuredClone(rest), recording: copy(recording), photo: copy(photo)};
}

beforeEach(() => {
  vi.useFakeTimers();
  vi.spyOn(console, 'warn').mockImplementation(() => {});
  vi.spyOn(console, 'error').mockImplementation(() => {});
  URL.createObjectURL = () => 'blob:test';
  URL.revokeObjectURL = () => {};
});
afterEach(() => {
  vi.useRealTimers();
  vi.unstubAllGlobals();
  vi.restoreAllMocks();
});

it('nothing is lost, there twice or joined to a wrong word in many visits', async () => {
  const [first, count] = [Number(process.env.SEED ?? 1), Number(process.env.COUNT ?? HISTORIES)];
  for (let seed = first; seed < first + count; seed++) {
    const history = new History(seed);
    for (let i = 0; i < STEPS; i++) await history.step();
    expect(await history.end(), `history ${seed}:\n${history.log.join('\n')}`).toEqual([]);
  }
}, 600_000);
