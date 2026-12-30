import {expect, test, type BrowserContext, type Page} from '@playwright/test';
import type {IEntry} from '$lib/dotnet-types';
import type {StoredWord} from '$project/add-words/word-store';

/**
 * Walks through random histories of the page for adding words, in one or two windows, and checks what the dictionary
 * has at the end: every answer once, with the meaning that was on the screen. A failure prints its history.
 * More of them: HISTORIES=100 (they start at the seed in FIRST_HISTORY).
 */
const FIRST = Number(process.env.FIRST_HISTORY ?? 1);
const COUNT = Number(process.env.HISTORIES ?? 8);
const STEPS = 14;

type Fault = 'none' | 'slow' | 'refused' | 'answer lost';
/** What the page calls, in place of the demo's own dictionary, which each window has for itself and forgets at a reload */
interface Backend {
  call(name: string, args: string): Promise<unknown>;
}
interface Answer {
  /** On the screen when it began. Undefined without a list. */
  prompt?: string;
  /** Typed as the meaning of this word */
  gloss?: string;
  /** Sounds and photos are, and texts are after Enter or an arrow. Other text waits on the device. */
  entered: boolean;
}

function randomNumbers(seed: number) {
  return () => {
    seed = (seed + 0x6D2B79F5) | 0;
    let t = Math.imul(seed ^ (seed >>> 15), 1 | seed);
    t = (t + Math.imul(t ^ (t >>> 7), 61 | t)) ^ t;
    return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
  };
}

class Dictionary {
  readonly entries = new Map<string, IEntry>();
  fault: Fault = 'none';

  async call(name: string, args: unknown[]): Promise<unknown> {
    const writes = /^(create|update|save)/.test(name);
    if (this.fault === 'slow') await pause(400);
    if (this.fault === 'refused' && writes) throw new Error('refused');
    const result = this.#do(name, args);
    if (this.fault === 'answer lost' && writes) throw new Error('no answer');
    return result;
  }

  #do(name: string, args: unknown[]): unknown {
    const all = [...this.entries.values()];
    switch (name) {
      case 'countEntries': return all.length;
      case 'getEntryOutlines': return all.sort((a, b) => a.id < b.id ? -1 : 1).slice(args[0] as number, (args[0] as number) + (args[1] as number));
      case 'getEntriesByIds': return all.filter(({id}) => (args[0] as string[]).includes(id));
      case 'getEntry': return this.entries.get(args[0] as string) ?? null;
      case 'searchEntries': return all.filter(({lexemeForm}) => lexemeForm.seh === args[0]);
      case 'createEntry': {
        const entry = args[0] as IEntry;
        if (this.entries.has(entry.id)) throw new Error('exists');
        this.entries.set(entry.id, entry);
        return entry;
      }
      case 'updateEntry': this.entries.set((args[1] as IEntry).id, args[1] as IEntry); return args[1];
      case 'createPicture': this.entries.get(args[0] as string)!.senses.find(({id}) => id === args[1])!.pictures.push(args[2] as never); return args[2];
      case 'saveFile': return {result: 'SavedLocally', mediaUri: args[0]};
      default: throw new Error(name);
    }
  }
}

/** Runs in the page */
function connect() {
  const {backend} = window as unknown as {backend: Backend['call']};
  const changes = new BroadcastChannel('test-dictionary');
  const names = ['countEntries', 'getEntryOutlines', 'getEntriesByIds', 'getEntry', 'searchEntries', 'createEntry', 'updateEntry', 'createPicture'];
  let utils: typeof window.__PLAYWRIGHT_UTILS__;
  Object.defineProperty(window, '__PLAYWRIGHT_UTILS__', {
    get: () => utils,
    set(value: typeof utils) {
      utils = value;
      const api = value.demoApi as unknown as Record<string, (...args: unknown[]) => Promise<unknown>>;
      const tellThisWindow = api.createEntry.bind(api);
      changes.onmessage = ({data}) => void tellThisWindow(data, {});
      for (const name of names) {
        api[name] = async (...args) => {
          const result = (await backend(name, JSON.stringify(args)) ?? undefined) as string;
          if (/^(create|update)Entry$/.test(name)) {
            changes.postMessage(result);
            void tellThisWindow(result, {});
          }
          return result;
        };
      }
      api.saveFile = async (file) => backend('saveFile', JSON.stringify([await (file as Blob).text()]));
      setTimeout(() => value.setHasHardwareKeyboard(false)); // a phone, where the text field can be hidden
    },
  });
  MediaDevices.prototype.getUserMedia = () => Promise.resolve({getTracks: () => []} as unknown as MediaStream);
  window.MediaRecorder = class {
    state = 'inactive';
    mimeType = 'audio/wav';
    onstart?: () => void;
    onstop?: () => void;
    ondataavailable?: (event: {data: Blob}) => void;
    start() {
      this.state = 'recording';
      setTimeout(() => this.onstart?.());
      this.ondataavailable?.({data: new Blob([(window as unknown as {nextSound: string}).nextSound])});
    }
    stop() {
      this.state = 'inactive';
      setTimeout(() => this.onstop?.());
    }
  } as unknown as typeof MediaRecorder;
}

const pause = (milliseconds: number) => new Promise(resolve => setTimeout(resolve, milliseconds));
const button = (name: string) => `button[title="${name}"], button[aria-label="${name}"]`;

class History {
  readonly answers = new Map<string, Answer>();
  readonly log: string[] = [];
  readonly windows: Page[] = [];
  readonly dictionary = new Dictionary();
  #made = 0;
  #lists = 0;

  constructor(private readonly context: BrowserContext, private readonly random: () => number) {}

  async open(): Promise<Page> {
    const page = await this.context.newPage();
    page.on('pageerror', ({message}) => this.log.push(`error in window ${this.windows.indexOf(page) + 1}: ${message}`));
    this.windows.push(page);
    await this.#load(page, () => page.goto('/testing/project-view/add-words'));
    return page;
  }

  async #load(page: Page, go: () => Promise<unknown>) {
    await go();
    await expect(page.locator(button('Add a photo'))).toBeVisible({timeout: 30_000});
    await expect(page.locator('footer[inert]')).toHaveCount(0);
  }

  #pick<T>(from: T[]): T {
    return from[Math.floor(this.random() * from.length)];
  }

  /** Presses it only if a person could, and says what was on the screen at that moment */
  #press(page: Page, selector: string, before?: string) {
    return page.evaluate(({selector, before}) => {
      const word = document.querySelector<HTMLInputElement>('#add-word');
      const target = document.querySelector<HTMLElement>(selector);
      const possible = !!target && !target.closest('[inert]') && !target.matches(':disabled') && target.checkVisibility();
      const seen = {
        possible,
        prompt: document.querySelector('[data-testid=prompt]')?.textContent ?? undefined,
        word: word?.value.trim() ?? '',
        gloss: document.querySelector<HTMLInputElement>('#add-gloss')?.value.trim() ?? '',
      };
      if (!possible) return seen;
      if (before) (window as unknown as {nextSound: string}).nextSound = before;
      if (target instanceof HTMLInputElement) target.dispatchEvent(new KeyboardEvent('keydown', {key: 'Enter', bubbles: true, cancelable: true}));
      else target.click();
      return seen;
    }, {selector, before});
  }

  #enter({possible, word, gloss}: {possible: boolean; word: string; gloss: string}) {
    if (!possible || !word) return;
    const answer = this.answers.get(word);
    if (!answer) throw new Error(`Nobody typed ${word}`);
    answer.entered = true;
    if (gloss) answer.gloss = gloss;
  }

  #new(kind: string): string {
    return `zz${kind}${++this.#made}`;
  }

  /** What can happen in one window, and how often */
  readonly #steps: Record<string, [number, (page: Page) => Promise<unknown>]> = {
    'type': [5, async (page) => {
      const text = this.#new('text');
      const prompt = await page.evaluate((text) => {
        const field = document.querySelector<HTMLInputElement>('#add-word');
        if (!field?.checkVisibility() || field.value || field.closest('[inert]')) return null;
        field.value = text;
        field.dispatchEvent(new Event('input', {bubbles: true}));
        return document.querySelector('[data-testid=prompt]')?.textContent ?? undefined;
      }, text);
      if (prompt !== null) this.answers.set(text, {prompt, entered: false});
      return prompt !== null && text;
    }],
    'press Enter': [3, async (page) => {
      const seen = await this.#press(page, '#add-word');
      this.#enter({...seen, gloss: ''});
      return seen.possible && seen.word;
    }],
    'type a meaning, Enter': [2, async (page) => {
      const gloss = this.#new('gloss');
      const typed = await page.evaluate((gloss) => {
        const field = document.querySelector<HTMLInputElement>('#add-gloss');
        if (!field?.checkVisibility() || !document.querySelector<HTMLInputElement>('#add-word')?.value) return false;
        field.value = gloss;
        field.dispatchEvent(new Event('input', {bubbles: true}));
        return true;
      }, gloss);
      if (!typed) return false;
      const seen = await this.#press(page, '#add-gloss');
      this.#enter(seen);
      return `${seen.word} ${seen.gloss}`;
    }],
    'keyboard': [2, async page => (await this.#press(page, button('Type a word'))).possible],
    'next': [4, page => this.#leave(page, button('Next'))],
    'back': [2, page => this.#leave(page, button('Back'))],
    'close the list': [1, page => this.#leave(page, button('Close the word list'))],
    'say': [3, async (page) => {
      const sound = this.#new('sound');
      const seen = await this.#press(page, button('Record a word'), sound);
      if (!seen.possible) return false;
      await expect(page.locator(button('Stop recording'))).toBeVisible();
      await pause(450); // a shorter one is a slip of the finger
      await this.#press(page, button('Stop recording'));
      this.answers.set(sound, {prompt: seen.prompt, entered: true});
      return sound;
    }],
    'photo': [2, async (page) => {
      const name = this.#new('photo');
      const prompt = await page.evaluate((name) => {
        const input = document.querySelector<HTMLInputElement>('[data-testid=photo-file]')!;
        if (document.querySelector('footer')!.inert || document.querySelector('[role=dialog]')) return null;
        const files = new DataTransfer();
        files.items.add(new File([name], 'photo.png', {type: 'image/png'}));
        input.files = files.files;
        input.dispatchEvent(new Event('change', {bubbles: true}));
        return document.querySelector('[data-testid=prompt]')?.textContent ?? undefined;
      }, name);
      if (prompt !== null) this.answers.set(name, {prompt, entered: true});
      return prompt !== null && name;
    }],
    'open the list, or another one': [2, async (page) => {
      const opened = await this.#leave(page, button('Another word list')) || (await this.#press(page, button('Word list'))).possible;
      if (!opened) return false;
      const field = page.getByLabel('One meaning per line');
      await pause(50);
      if (!await field.isVisible()) return 'the same one';
      const first = this.#lists++ * 2;
      await field.fill([0, 1, 2, 3].map(i => `zzmeaning${first + i}`).join('\n'));
      await page.getByRole('button', {name: /^Start with/}).press('Enter'); // a message may lie over it
      await expect(page.getByRole('dialog')).toBeHidden();
      return `from zzmeaning${first}`;
    }],
    'reload': [2, async (page) => {
      await this.#isKept(page);
      await this.#load(page, () => page.reload());
    }],
    'close the window': [1, async (page) => {
      await this.#isKept(page);
      this.windows.splice(this.windows.indexOf(page), 1);
      await page.close();
      if (!this.windows.length) await this.open();
    }],
    'open a window': [3, async () => this.windows.length < 2 && !!await this.open()],
    'the backend is': [3, async (page) => {
      this.dictionary.fault = this.#pick(['none', 'none', 'slow', 'refused', 'answer lost']);
      if (this.dictionary.fault === 'none') await this.#comeBack(page);
      return this.dictionary.fault;
    }],
  };

  async #leave(page: Page, selector: string) {
    const seen = await this.#press(page, selector);
    this.#enter(seen);
    return seen.possible && (seen.word || true);
  }

  /** A person looks at this window, and it can reach the backend. The test browser itself never leaves a window. */
  #comeBack(page: Page) {
    return page.evaluate(() => ['focus', 'fwlite-connection-restored'].forEach(name => window.dispatchEvent(new Event(name))));
  }

  /** One that is possible at this moment */
  async step() {
    const names = Object.entries(this.#steps).flatMap(([name, [weight]]) => Array<string>(weight).fill(name));
    while (!await this.try(this.#pick(names)));
  }

  async try(name: string): Promise<boolean> {
    const page = this.#pick(this.windows);
    const number = this.windows.indexOf(page) + 1;
    const result = await this.#steps[name][1](page);
    if (result === false || result === '') return false;
    this.log.push(`window ${number}: ${name} ${typeof result === 'string' ? result : ''}`.trim());
    if (this.random() < 0.5) await pause(this.random() * 400);
    return true;
  }

  /** Everything that can be saved is, once the backend answers again */
  async check() {
    this.dictionary.fault = 'none';
    await this.#isKept(this.windows[0]); // or an empty store could mean that the last answer isn't there yet
    await expect.poll(async () => {
      for (const page of this.windows) await this.#comeBack(page);
      return this.#unsaved(this.windows[0]);
    }, {timeout: 20_000, message: 'All of it is saved'}).toEqual([]);

    const waiting = await this.windows[0].evaluate(() => Object.entries(localStorage)
      .filter(([key]) => key.startsWith('add-words-draft:')).map(([, draft]) => (JSON.parse(draft as string) as {word: string}).word));
    const entries = [...this.dictionary.entries.values()].map(({lexemeForm, senses}) => ({
      parts: [...Object.values(lexemeForm), ...senses.flatMap(({pictures}) => pictures.map(({mediaUri}) => mediaUri))],
      meanings: senses.flatMap(({gloss}) => Object.values(gloss)),
    }));
    for (const [part, {prompt, gloss, entered}] of this.answers) {
      const having = entries.filter(({parts}) => parts.includes(part));
      if (!entered && !having.length) {
        expect(waiting.filter(word => word === part), `${part} waits once`).toHaveLength(1);
        continue;
      }
      expect(having, `${part} is saved once`).toHaveLength(1);
      if (prompt || gloss) expect(having[0].meanings, `the meaning of ${part}`).toEqual([prompt ?? gloss]);
      else expect(having[0].meanings.filter(meaning => meaning.startsWith('zzmeaning')), `${part} has no meaning of a list`).toEqual([]);
    }
    expect(entries.flatMap(({parts}) => parts).filter(part => !this.answers.has(part)), 'nothing else is saved').toEqual([]);
    expect(this.log.filter(line => line.startsWith('error'))).toEqual([]);
  }

  /** Closing takes a person longer than storing an answer takes the page. For text without that moment: add-words-windows. */
  async #isKept(page: Page) {
    await expect.poll(async () => {
      const kept = [...this.dictionary.entries.values(), ...await this.#stored(page)].map(word => JSON.stringify(word)).join();
      return [...this.answers].filter(([part, {entered}]) => entered && !new RegExp(`${part}\\b`).test(kept)).map(([part]) => part);
    }, {timeout: 3000, intervals: [20], message: 'It is stored at once'}).toEqual([]);
  }

  async #unsaved(page: Page): Promise<string[]> {
    return (await this.#stored(page)).map(({word, id}) => word ?? id);
  }

  /** What the device keeps until it is saved, with what is in the files */
  #stored(page: Page): Promise<{id: string; word?: string; files: string[]}[]> {
    return page.evaluate(async () => {
      const database = await new Promise<IDBDatabase>((resolve, reject) => {
        const request = indexedDB.open('fw-lite-add-words');
        request.onsuccess = () => resolve(request.result);
        request.onerror = () => reject(request.error!);
      });
      const words = database.objectStoreNames.length ? await new Promise<StoredWord[]>((resolve) => {
        const request = database.transaction('words').objectStore('words').getAll();
        request.onsuccess = () => resolve(request.result as StoredWord[]);
      }) : [];
      database.close();
      return Promise.all(words.map(async ({id, word, recording, photo}) =>
        ({id, word, files: await Promise.all([recording, photo].map(file => new Blob(file?.pieces).text()))})));
    });
  }
}

for (let seed = FIRST; seed < FIRST + COUNT; seed++) {
  test(`history ${seed}`, async ({context}) => {
    test.setTimeout(120_000);
    const history = new History(context, randomNumbers(seed));
    await context.exposeFunction('backend', (name: string, args: string) => history.dictionary.call(name, JSON.parse(args) as unknown[]));
    await context.addInitScript(connect);
    await context.route(({pathname, search}) => pathname.endsWith('.wasm') && !search, route => route.abort()); // the sounds aren't real
    try {
      await history.open();
      for (const name of ['keyboard', 'open the list, or another one']) await history.try(name); // where most can go wrong
      for (let i = 0; i < STEPS; i++) await history.step();
      await history.check();
      if (process.env.SHOW_HISTORIES) console.log(`Passed ${seed}:\n${history.log.join('\n')}`);
    } catch (error) {
      console.log(`History ${seed}:\n${history.log.join('\n')}`);
      throw error;
    }
  });
}
