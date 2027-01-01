import {expect, test, type BrowserContext, type Page} from '@playwright/test';
import type {IEntry, ISemanticDomain} from '$lib/dotnet-types';
import type {StoredWord} from '$project/add-words/word-store';

/**
 * Walks through random histories of the page for adding words, in one or two windows, and checks what the dictionary
 * has at the end: every answer once, with the meaning that was on the screen, and sounds and photos with their word. A failure prints its history.
 * More of them: HISTORIES=100 (they start at the seed in FIRST_HISTORY).
 */
const FIRST = Number(process.env.FIRST_HISTORY ?? 1);
const COUNT = Number(process.env.HISTORIES ?? 8);
const STEPS = 14;

/** Stalled: nothing is answered until that is over */
type Fault = 'none' | 'slow' | 'stalled' | 'refused' | 'answer lost';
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
  /** Not only its first Enter, after which the meaning is still to come */
  complete?: boolean;
  window: Page;
  /** In the order in which they were made. For a text: when it was entered. */
  number?: number;
  /** The word on the card that lacked this sound or photo */
  lacking?: string;
  /** Typed again with its meaning while the dictionary had it */
  again?: boolean;
  /** Its first Enter and the end of the window came so close that the text may wait in the field once more */
  mayWait?: boolean;
  /** The word was taken off with the bin in this window, and nobody put it back */
  removed?: Page;
  /** Somebody wrote a note in the word, so the bin never deletes it. If its text is entered again, there are two. */
  noted?: boolean;
  /** Chosen when it was begun, with the name that is on the screen */
  topic?: string;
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
    const writes = /^(create|update|save|add|delete)/.test(name);
    if (this.fault === 'slow') await pause(400);
    while (this.fault === 'stalled') await pause(20);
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
      case 'updateEntryIfUnchanged': {
        const [before, after] = args as IEntry[];
        if (JSON.stringify(before) !== JSON.stringify(this.entries.get(after.id))) return null;
        this.entries.set(after.id, after);
        return after;
      }
      case 'deleteEntryIfUnchanged': {
        const [seen] = args as IEntry[];
        return JSON.stringify(seen) === JSON.stringify(this.entries.get(seen.id)) && this.entries.delete(seen.id);
      }
      case 'addSemanticDomainToSense': {
        const sense = all.flatMap(({senses}) => senses).find(({id}) => id === args[0])!;
        const topic = args[1] as ISemanticDomain;
        if (!sense.semanticDomains.some(({id}) => id === topic.id)) sense.semanticDomains.push(topic);
        return;
      }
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
  const names = ['countEntries', 'getEntryOutlines', 'getEntriesByIds', 'getEntry', 'searchEntries', 'createEntry', 'updateEntryIfUnchanged', 'createPicture', 'addSemanticDomainToSense', 'deleteEntryIfUnchanged'];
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
          if (result && /^(create|update)Entry/.test(name)) {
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
  #answered = 0;
  /** What the round arrow of a window brings back */
  readonly #undo = new Map<Page, string[]>();
  /** The word that came back keeps the topic it had, whatever was chosen meanwhile, and so do the parts added to it */
  readonly #hasOldWord = new Set<Page>();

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
    this.#hasOldWord.delete(page);
    await expect(page.locator('footer:not([inert])')).toHaveCount(1, {timeout: 30_000}); // hidden at the end of a list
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
        topic: document.querySelector('button[title="Change the topic"] span:last-child')?.textContent ?? undefined,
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

  #enter(page: Page, {possible, word, gloss, topic}: {possible: boolean; word: string; gloss: string; topic?: string}, complete = true) {
    if (!possible || !word) return;
    const answer = this.answers.get(word);
    if (!answer) throw new Error(`Nobody typed ${word}`);
    if (!answer.entered && !this.#hasOldWord.has(page)) answer.topic = topic;
    answer.entered = true;
    answer.removed = undefined; // the field had it still
    answer.complete ||= complete;
    answer.window = page;
    answer.number ??= this.#answered++;
    if (gloss) answer.gloss = gloss;
  }

  #new(kind: string): string {
    return `zz${kind}${++this.#made}`;
  }

  /** What can happen in one window, and how often */
  readonly #steps: Record<string, [number, (page: Page) => Promise<unknown>]> = {
    'type': [5, page => this.#type(page)],
    'press Enter': [3, async (page) => {
      const seen = await this.#press(page, '#add-word');
      this.#enter(page, {...seen, gloss: ''}, seen.prompt !== undefined);
      return seen.possible && seen.word;
    }],
    'type a meaning, Enter': [2, page => this.#typeMeaning(page)],
    'type a word and its meaning, Enter': [3, async (page) => {
      const text = await this.#type(page);
      return text && (await this.#typeMeaning(page) || text);
    }],
    'type a word again and its meaning, Enter': [2, async (page) => {
      const saved = [...this.dictionary.entries.values()];
      const text = this.#pick([...this.answers].filter(([text, {gloss, complete, removed}]) => gloss && complete && (!removed || removed === page)
        && saved.some(({lexemeForm, senses}) => lexemeForm.seh === text && senses.some(sense => sense.gloss.en === gloss))).map(([text]) => text));
      if (!text) return false;
      const answer = this.answers.get(text)!;
      const typed = await page.evaluate(({text, gloss}) => {
        const [word, meaning] = ['#add-word', '#add-gloss'].map(field => document.querySelector<HTMLInputElement>(field));
        if (!meaning?.checkVisibility() || word!.value || word!.closest('[inert]')) return null;
        const topic = document.querySelector('button[title="Change the topic"] span:last-child')?.textContent ?? '';
        for (const [field, value] of [[word!, text], [meaning, gloss]] as const) {
          field.value = value;
          field.dispatchEvent(new Event('input', {bubbles: true}));
          field.dispatchEvent(new KeyboardEvent('keydown', {key: 'Enter', bubbles: true, cancelable: true}));
        }
        return topic;
      }, {text, gloss: answer.gloss!});
      if (typed === null) return false;
      Object.assign(answer, {again: true, window: page, removed: undefined});
      if (typed) answer.topic = typed;
      return `${text} ${typed}`;
    }],
    'bin': [9, async (page) => {
      const before = (await this.#stored(page)).filter(({removed}) => removed).map(({id}) => id);
      const text = await page.locator('[data-testid=word-card] p').allTextContents();
      if ([...this.answers].some(([part, {again}]) => again && text.some(shown => new RegExp(`${part}\\b`).test(shown)))) return false;
      if (!(await this.#press(page, 'button[title="Remove this word"]')).possible) return false;
      let removed: string[] | undefined;
      await expect.poll(async () => removed = (await this.#stored(page)).find(word => word.removed && !before.includes(word.id))?.parts, {intervals: [20], message: 'The removal is stored at once'}).toBeDefined();
      const answers = removed!.map(part => this.answers.get(part)).filter(answer => !!answer);
      // A note that somebody wrote earlier also keeps what the word got since
      const noted = answers.some(({noted}) => noted);
      for (const answer of answers) Object.assign(answer, noted ? {noted} : {removed: page});
      this.#undo.set(page, removed!);
      return removed!.join();
    }],
    'put it back': [6, async (page) => {
      if (!(await this.#press(page, 'button[title="Put the word back"]')).possible) return false;
      this.#hasOldWord.add(page);
      const parts = this.#undo.get(page)!;
      for (const part of parts) if (this.answers.has(part)) this.answers.get(part)!.removed = undefined;
      return parts.join();
    }],
    'somebody writes a note in the removed word': [6, async (page) => {
      if (!await page.locator('button[title="Put the word back"]').isVisible()) return false;
      const parts = this.#undo.get(page)!;
      const entry = [...this.dictionary.entries.values()].find(entry => parts.every(part => JSON.stringify(entry).includes(`"${part}"`)));
      if (!entry) return false;
      entry.note = {en: {spans: [{text: 'a note', ws: 'en'}]}};
      for (const part of parts) if (this.answers.has(part)) Object.assign(this.answers.get(part)!, {noted: true, removed: undefined});
      return parts.join();
    }],
    'empty the field': [1, async (page) => {
      const word = await page.evaluate(() => {
        const field = document.querySelector<HTMLInputElement>('#add-word');
        if (!field?.checkVisibility() || field.closest('[inert]')) return '';
        const {value} = field;
        field.value = '';
        field.dispatchEvent(new Event('input', {bubbles: true}));
        return value;
      });
      const answer = this.answers.get(word);
      if (answer?.removed) return word;
      if (answer?.entered) answer.complete = true; // the device has to keep it now
      else this.answers.delete(word); // the person took it back
      return word;
    }],
    'choose a topic': [2, async (page) => {
      for (const name of ['No topic', 'Next topic']) {
        if (this.random() < 0.5 && (await this.#press(page, `button[title^="${name}"]`)).possible) return name;
      }
      if (!(await this.#press(page, 'button[title="Choose a topic"]')).possible) return false;
      await expect(page.locator('[data-topic]').first()).toBeVisible();
      await this.#pick(await page.locator('[data-topic]').all()).press('Enter');
      await expect(page.getByRole('dialog')).toBeHidden();
      return await page.locator('button[title="Change the topic"]').innerText();
    }],
    'keyboard': [2, async page => (await this.#press(page, button('Type a word'))).possible],
    'next': [4, page => this.#leave(page, button('Next'))],
    'back': [2, page => this.#leave(page, button('Back'))],
    'close the list': [1, page => this.#leave(page, button('Close the list of meanings'))],
    'say': [3, async (page) => {
      const sound = this.#new('sound');
      const lacking = await this.#lacking(page, 'button[title=Play], button[title=Pause]');
      const seen = await this.#press(page, button('Record a word'), sound);
      if (!seen.possible) return false;
      await expect(page.locator(button('Stop recording'))).toBeVisible();
      await pause(450); // a shorter one is a slip of the finger
      await this.#press(page, button('Stop recording'));
      this.answers.set(sound, {prompt: seen.prompt, topic: this.#hasOldWord.has(page) ? undefined : seen.topic, entered: true, window: page, number: this.#answered++, lacking});
      return sound;
    }],
    'photo': [2, async (page) => {
      const name = this.#new('photo');
      const lacking = await this.#lacking(page, 'img');
      const seen = await page.evaluate((name) => {
        const input = document.querySelector<HTMLInputElement>('[data-testid=photo-file]')!;
        if (document.querySelector('footer')!.inert || document.querySelector('[role=dialog]')) return undefined;
        const files = new DataTransfer();
        files.items.add(new File([name], 'photo.png', {type: 'image/png'}));
        input.files = files.files;
        input.dispatchEvent(new Event('change', {bubbles: true}));
        return {
          prompt: document.querySelector('[data-testid=prompt]')?.textContent ?? undefined,
          topic: document.querySelector('button[title="Change the topic"] span:last-child')?.textContent ?? undefined,
        };
      }, name);
      if (seen) this.answers.set(name, {...seen, ...(this.#hasOldWord.has(page) && {topic: undefined}), entered: true, window: page, number: this.#answered++, lacking});
      return !!seen && name;
    }],
    'open the list, or another one': [2, async (page) => {
      if (this.dictionary.fault === 'stalled') return false; // the dialog waits until the dictionary is read
      const opened = await this.#leave(page, button('Another list of meanings')) || (await this.#press(page, button('List of meanings'))).possible;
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
      await this.#beforeItEnds(page);
      await this.#load(page, () => page.reload());
    }],
    'close the window': [1, async (page) => {
      await this.#beforeItEnds(page);
      this.windows.splice(this.windows.indexOf(page), 1);
      await page.close();
      if (!this.windows.length) await this.open();
    }],
    'open a window': [3, async () => this.windows.length < 2 && !!await this.open()],
    'the backend is': [3, async (page) => {
      this.dictionary.fault = this.#pick(['none', 'none', 'slow', 'stalled', 'stalled', 'refused', 'answer lost']);
      if (this.dictionary.fault === 'none') await this.#comeBack(page);
      return this.dictionary.fault;
    }],
  };

  async #type(page: Page) {
    const text = this.#new('text');
    const prompt = await page.evaluate((text) => {
      const field = document.querySelector<HTMLInputElement>('#add-word');
      if (!field?.checkVisibility() || field.value || field.closest('[inert]')) return null;
      field.value = text;
      field.dispatchEvent(new Event('input', {bubbles: true}));
      return document.querySelector('[data-testid=prompt]')?.textContent ?? undefined;
    }, text);
    if (prompt !== null) this.answers.set(text, {prompt, entered: false, window: page});
    return prompt !== null && text;
  }

  async #typeMeaning(page: Page) {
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
    this.#enter(page, seen);
    return `${seen.word} ${seen.gloss}`;
  }

  async #leave(page: Page, selector: string) {
    const seen = await this.#press(page, selector);
    this.#enter(page, seen);
    return seen.possible && (seen.word || true);
  }

  /** A person looks at this window, and it can reach the backend. The test browser itself never leaves a window. */
  #comeBack(page: Page) {
    return page.evaluate(() => ['focus', 'fwlite-connection-restored'].forEach(name => window.dispatchEvent(new Event(name))));
  }

  /** The word on the card, if a sound or photo that is taken now is for it */
  #lacking(page: Page, part: string) {
    return page.evaluate((part) => {
      const card = document.querySelector('[data-testid=word-card]');
      return card && !card.querySelector(part) && card.querySelector('p')?.firstChild?.textContent?.trim() || undefined;
    }, part);
  }

  /** One that is possible at this moment */
  async step() {
    const names = Object.entries(this.#steps).flatMap(([name, [weight]]) => Array<string>(weight).fill(name));
    while (!await this.try(this.#pick(names)));
  }

  /** A word, and the same one again while nobody knows that the dictionary has it */
  async typeTwice(then: 'nothing' | 'a photo' | 'the app closes') {
    const [page] = this.windows;
    await this.try('type a word and its meaning, Enter');
    await expect.poll(() => this.dictionary.entries.size).toBe(1);
    await expect.poll(() => this.#unsaved(page)).toEqual([]);
    this.stall();
    expect(await this.try('type a word again and its meaning, Enter')).toBe(true);
    if (then === 'a photo') await this.try('photo');
    if (then === 'the app closes') {
      await expect.poll(() => this.#stored(page)).toMatchObject([{unchecked: true}]);
      await this.try('reload');
      await this.try('keyboard');
    }
    this.dictionary.fault = 'none';
    await expect(page.getByText(then === 'a photo' ? 'This one was added too.' : 'is already in the dictionary.')).toBeVisible();
    await expect.poll(() => this.#unsaved(page)).toEqual([]);
  }

  /** A word is taken off, and then this happens */
  async bin(then: 'reload' | 'put it back' | 'somebody writes a note in the removed word') {
    await this.try(this.#pick(['say', 'photo']));
    if (then !== 'reload' || this.random() < 0.5) await expect.poll(() => this.#unsaved(this.windows[0])).toEqual([]);
    expect(await this.try('bin')).toBe(true);
    expect(await this.try(then)).toBe(true);
  }

  stall() {
    this.dictionary.fault = 'stalled';
    this.log.push('the backend is stalled');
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
    // Nothing else is done after the bin, and the app is closed
    for (const page of this.windows) if (await page.locator('button[title="Put the word back"]').isVisible()) await this.#load(page, () => page.reload());
    await this.#isKept(this.windows[0]); // or an empty store could mean that the last answer isn't there yet
    await expect.poll(async () => {
      for (const page of this.windows) await this.#comeBack(page);
      return this.#unsaved(this.windows[0]);
    }, {timeout: 20_000, message: 'All of it is saved'}).toEqual([]);

    const waiting = await this.#drafts(this.windows[0]);
    const entries = [...this.dictionary.entries.values()].map(({lexemeForm, senses}) => ({
      parts: [...Object.values(lexemeForm), ...senses.flatMap(({pictures}) => pictures.map(({mediaUri}) => mediaUri))],
      topics: senses.flatMap(({semanticDomains}) => semanticDomains.flatMap(({name}) => Object.values(name))),
      meanings: senses.flatMap(({gloss}) => Object.values(gloss)),
    }));
    for (const [part, {prompt, gloss, entered, mayWait, again, topic, removed, noted}] of this.answers) {
      const having = entries.filter(({parts}) => parts.includes(part));
      if (noted) {
        expect(having.length, `${part} stays with its note`).toBeGreaterThan(0);
        continue;
      }
      if (removed) {
        expect(having, `${part} was removed`).toEqual([]);
        continue;
      }
      if (!entered && !having.length) {
        expect(waiting.filter(word => word === part), `${part} waits once`).toHaveLength(1);
        continue;
      }
      if (mayWait && !having.length && waiting.includes(part)) continue;
      // Typed again, it is only added for its own sound or photo
      if (again) expect(having.filter(({parts}) => parts.length === 1).length, `${part} is there twice for nothing`).toBeLessThanOrEqual(1);
      expect(having.length, `${part} is saved ${again ? '' : 'once'}`)[again ? 'toBeGreaterThan' : 'toBe'](again ? 0 : 1);
      if (topic) expect(having.flatMap(({topics}) => topics), `the topic of ${part}`).toContain(topic);
      if (prompt || gloss) for (const {meanings} of having) expect(meanings, `the meaning of ${part}`).toEqual([prompt ?? gloss]);
      else expect(having[0].meanings.filter(meaning => meaning.startsWith('zzmeaning')), `${part} has no meaning of a list`).toEqual([]);
      this.#checkTogether(part, having[0].parts);
    }
    expect(entries.flatMap(({parts}) => parts).filter(part => !this.answers.has(part)), 'nothing else is saved').toEqual([]);
    expect(this.log.filter(line => line.startsWith('error'))).toEqual([]);
  }

  /** A sound or photo is with the word that was on the card, or else at most with the text entered right before or after it */
  #checkTogether(part: string, parts: string[]) {
    const {number, window, lacking} = this.answers.get(part)!;
    if (part.startsWith('zztext') || number === undefined) return;
    if (lacking) return expect(parts, `${part} is with the word on the card`).toContain(lacking);
    const text = parts.find(other => other.startsWith('zztext'));
    if (text && this.answers.get(text)?.again) return;
    const textNumber = text && this.answers.get(text)?.number;
    if (typeof textNumber !== 'number') return;
    const [from, to] = [number, textNumber].sort((a, b) => a - b);
    const between = [...this.answers].filter(([other, answer]) => other.startsWith('zztext') && answer.window === window && answer.number! > from && answer.number! < to);
    expect(between.map(([other]) => other), `entered between ${part} and its text ${text}`).toEqual([]);
  }

  /**
   * Text after only one Enter is still in the field when nobody could say whether the word is new. Then it waits there
   * again. A window can also end at the very moment of an Enter, but a sound or photo takes a moment to be stored.
   */
  async #beforeItEnds(page: Page) {
    const saved = async () => JSON.stringify([...this.dictionary.entries.values(), ...await this.#stored(page)]);
    const isIn = (part: string, all: string) => new RegExp(`${part}\\b`).test(all);
    let all = await saved();
    if (this.random() < 0.5 || [...this.answers].some(([part, {entered, removed}]) => entered && !removed && !part.startsWith('zztext') && !isIn(part, all))) {
      await this.#isKept(page);
      all = await saved();
    }
    const onDevice = JSON.stringify(await this.#stored(page));
    for (const [part, answer] of this.answers) {
      if (answer.again && answer.window === page && !isIn(part, onDevice)) answer.topic = undefined; // it may be in the field only
      if (!answer.entered || answer.removed || isIn(part, all)) continue;
      if (answer.complete) answer.mayWait = true;
      else answer.entered = false;
    }
  }

  /** Closing takes a person longer than storing an answer takes the page. For text without that moment: add-words-windows. */
  async #isKept(page: Page) {
    await expect.poll(async () => {
      const kept = [...this.dictionary.entries.values(), ...await this.#stored(page)].map(word => JSON.stringify(word)).join();
      return [...this.answers].filter(([part, {entered, removed}]) => entered && !removed && !new RegExp(`${part}\\b`).test(kept))
        .map(([part]) => part);
    }, {timeout: 3000, intervals: [20], message: 'It is stored at once'}).toEqual([]);
  }

  #drafts(page: Page): Promise<string[]> {
    return page.evaluate(() => Object.entries(localStorage)
      .filter(([key]) => key.startsWith('add-words-draft:')).map(([, draft]) => (JSON.parse(draft as string) as {word: string}).word));
  }

  async #unsaved(page: Page): Promise<string[]> {
    return (await this.#stored(page)).filter(({waitsForWord}) => !waitsForWord).map(({word, id}) => word ?? id);
  }

  /** What the device keeps until it is saved, with what is in the files */
  #stored(page: Page): Promise<{id: string; word?: string; unchecked?: boolean; removed?: boolean; waitsForWord: boolean; files: string[]; parts: string[]}[]> {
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
      return Promise.all(words.map(async ({id, word, unchecked, removed, recording, photo, glossLanguage, saved}) => {
        const files = await Promise.all([recording, photo].map(file => new Blob(file?.pieces).text()));
        // A photo for a line of the list is kept after it is saved, until the line has a word
        const waitsForWord = !word && !recording && !removed && !!glossLanguage && !!photo?.mediaUri && photo.mediaUri === saved?.photo;
        return {id, word, unchecked, removed, waitsForWord, files, parts: [word ?? '', ...files].filter(Boolean)};
      }));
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
      // Where most can go wrong. While nothing is answered, words can wait for each other only without a list
      await history.try('keyboard');
      if (seed % 2) await history.try('open the list, or another one');
      else {
        const then = ([undefined, 'the app closes', 'a photo', 'nothing'] as const)[seed / 2 % 4];
        if (then) await history.typeTwice(then);
        if (seed % 4) history.stall();
      }
      const thenBin = (['reload', 'put it back', 'somebody writes a note in the removed word'] as const)[seed % 3];
      if (!history.answers.size) await history.bin(thenBin);
      for (let i = 0; i < STEPS; i++) await history.step();
      await history.check();
      if (process.env.SHOW_HISTORIES) console.log(`Passed ${seed}:\n${history.log.join('\n')}`);
    } catch (error) {
      console.log(`History ${seed}:\n${history.log.join('\n')}`);
      throw error;
    }
  });
}
