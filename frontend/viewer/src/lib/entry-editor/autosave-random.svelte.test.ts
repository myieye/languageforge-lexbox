import {flushSync, tick} from 'svelte';
import {afterEach, beforeEach, describe, expect, it, vi} from 'vitest';

import {Autosave} from './autosave.svelte';
import {keepStart, mergeEdit, mergeEdits, same, undoEdits, type Edit} from './merge-edit';

// onSettled needs a component otherwise
vi.mock('svelte', async (original) => ({...(await original<object>()), onDestroy: () => {}}));

/**
 * Random edits against a backend that answers late, refuses, loses the connection and is changed by others.
 * Every text is unique, so it can be followed: a typed one must reach the backend, be shown as not saved, or be
 * replaced by the user; and a save must never write a text that the user didn't type there.
 */
type Rich = {spans: {text: string; ws?: string}[]};
type Example = {id: string; sentence: Record<string, Rich>};
type Sense = {id: string; gloss: Record<string, string>; definition: Record<string, Rich>; exampleSentences: Example[]};
type Entry = {id: string; lexemeForm: Record<string, string>; note: Record<string, Rich>; senses: Sense[]};
type Item = {id: string};

const runs = Number(process.env.RANDOM_RUNS ?? 50);
const steps = 60;

function random(seed: number) {
  function next() { // mulberry32
    seed = (seed + 0x6d2b79f5) | 0;
    let t = Math.imul(seed ^ (seed >>> 15), 1 | seed);
    t = (t + Math.imul(t ^ (t >>> 7), 61 | t)) ^ t;
    return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
  }
  return {
    chance: (p: number) => next() < p,
    int: (max: number) => Math.floor(next() * max),
    pick: <T>(list: T[]): T => list[Math.floor(next() * list.length)],
  };
}

function copy<T>(value: T): T {
  return JSON.parse(JSON.stringify(value)) as T;
}

function textOf(value: unknown): string {
  return typeof value === 'string' ? value : ((value as Rich | undefined)?.spans ?? []).map((s) => s.text).join('');
}

type Field = {path: string; kind: 'plain' | 'rich'; read: (e: Entry) => unknown; write: (e: Entry, value: unknown) => boolean};

function field(kind: Field['kind'], path: string, find: (e: Entry) => Record<string, unknown> | undefined, ws: string): Field {
  return {
    kind, path: `${path}.${ws}`,
    read: (e) => find(e)?.[ws],
    write: (e, value) => {
      const owner = find(e);
      if (owner) owner[ws] = value;
      return !!owner;
    },
  };
}

function fieldsOf(entry: Entry): Field[] {
  function sense(e: Entry, id: string) {
    return e.senses.find((s) => s.id === id);
  }
  return [
    field('plain', 'lexemeForm', (e) => e.lexemeForm, 'seh'),
    field('rich', 'note', (e) => e.note, 'en'),
    ...entry.senses.flatMap((s) => [
      field('plain', `${s.id}.gloss`, (e) => sense(e, s.id)?.gloss, 'en'),
      field('plain', `${s.id}.gloss`, (e) => sense(e, s.id)?.gloss, 'fr'),
      field('rich', `${s.id}.definition`, (e) => sense(e, s.id)?.definition, 'en'),
      ...s.exampleSentences.map((x) =>
        field('rich', `${x.id}.sentence`, (e) => e.senses.flatMap((s) => s.exampleSentences).find((y) => y.id === x.id)?.sentence, 'seh')),
    ]),
  ];
}

/** Like EntrySync: writes only what differs between before and after, on whatever is stored now. */
class Backend {
  entry: Entry;
  history = new Set<string>();
  /** Accepted for something that was deleted elsewhere, so only the project's history has it. */
  onDeleted = new Set<string>();
  readonly #known = new Set<string>();
  /** texts written by a save, by field */
  written: {path: string; text: string}[] = [];

  constructor(entry: Entry) {
    this.entry = entry;
    this.know();
  }

  know() {
    for (const s of this.entry.senses) [s, ...s.exampleSentences].forEach((x) => this.#known.add(x.id));
  }

  store(value: unknown): unknown {
    if (typeof value === 'string') return value.normalize('NFD');
    return {spans: (value as Rich).spans.map((s) => ({...s, text: s.text.normalize('NFD')}))};
  }

  update(before: Entry, after: Entry) {
    const ids = [...before.senses, ...before.senses.flatMap((s) => s.exampleSentences)].map((x) => x.id);
    // An edit to a deleted sense changes nothing; one to a sense that never arrived is refused
    if (!ids.every((id) => this.#known.has(id))) throw new Error('not found');
    this.#items(before.senses, after.senses, this.entry.senses, (b, a, c) =>
      this.#items(b?.exampleSentences ?? [], a.exampleSentences, c.exampleSentences, () => {}));
    this.know();
    for (const f of fieldsOf(after)) {
      const [was, is] = [textOf(f.read(before)), textOf(f.read(after))];
      if (was === is) continue;
      if (!f.write(this.entry, is ? this.store(f.read(after)) : undefined)) {
        this.onDeleted.add(is.normalize('NFD'));
        continue;
      }
      this.history.add(is.normalize('NFD'));
      this.written.push({path: f.path, text: is.normalize('NFD')});
    }
  }

  #items<T extends Item>(before: T[], after: T[], current: T[], each: (b: T | undefined, a: T, c: T) => void) {
    for (const b of before) {
      const i = current.findIndex((c) => c.id === b.id);
      if (i >= 0 && !after.some((a) => a.id === b.id)) current.splice(i, 1);
    }
    after.forEach((a, i) => {
      if (before.some((b) => b.id === a.id) || current.some((c) => c.id === a.id)) return;
      // the texts are written by update()
      const created = JSON.parse(JSON.stringify(a), (key, value: unknown) =>
        (['gloss', 'definition', 'sentence'].includes(key) ? {} : value)) as T;
      current.splice(i, 0, created);
    });
    function ids(list: T[], other: T[]) {
      return list.map((x) => x.id).filter((id) => other.some((o) => o.id === id));
    }
    if (ids(before, after).join() !== ids(after, before).join()) {
      function position(x: T) {
        return after.findIndex((a) => a.id === x.id);
      }
      const sorted = current.filter((c) => position(c) >= 0).sort((a, b) => position(a) - position(b));
      current.forEach((c, i) => {
        if (position(c) >= 0) current[i] = sorted.shift()!;
      });
    }
    for (const a of after) {
      const c = current.find((x) => x.id === a.id);
      if (c) each(before.find((b) => b.id === a.id), a, c);
    }
  }
}

function connection(state: 'lost' | 'restored') {
  window.dispatchEvent(new Event(`fwlite-connection-${state}`));
}

/** The parts of EntryView and the fields that decide what is saved. */
class Screen {
  shown!: Entry; // shownSnapshot
  entry!: Entry;
  bases = new WeakMap<Entry, Entry>();
  dirty = new Map<string, {field: Field; value: unknown; start: unknown}>();
  lastLoad = 0;
  closed = false;
  refused = new WeakMap<Entry, Edit<Entry>[]>();

  constructor(readonly autosave: Autosave<Entry>, readonly load: () => Promise<Entry>, readonly report: (texts: string[]) => void) {}

  async open() {
    const loaded = await this.load();
    if (this.closed) return;
    this.setEntry(copy(this.autosave.withUnsaved(loaded.id, loaded)!));
  }

  setEntry(entry: Entry) {
    const removed: Field[] = [];
    this.shown = copy(entry);
    const previous = this.entry;
    this.entry = entry;
    for (const {field, value} of this.dirty.values()) if (!field.write(entry, value)) removed.push(field);
    const before = previous && this.startOf(previous);
    this.bases.set(entry, before ? keepStart(before, copy(entry), this.shown) : this.shown);
    // Rich text saves when it is removed
    for (const f of removed) {
      this.dirty.delete(f.path);
      if (f.kind === 'rich') this.save(previous);
    }
  }

  async refresh() {
    const thisLoad = ++this.lastLoad;
    const refreshed = await this.load();
    if (this.closed || thisLoad !== this.lastLoad || this.autosave.hasUnsaved(refreshed.id)) return;
    const [shown, edited] = [this.shown, this.entry];
    this.setEntry(refreshed);
    if (!edited) return;
    const {merged: known} = mergeEdits(this.refused.get(edited) ?? [], shown);
    const {conflicts} = mergeEdit<Entry>(known, edited, this.shown);
    const texts = conflicts.flatMap((c) => (c.deleted ? c.texts : []));
    if (texts.length) this.report(texts);
  }

  type(f: Field, text: string) {
    const value = f.kind === 'plain' ? text : {spans: text ? [{text, ws: f.path.split('.').at(-1)}] : []};
    this.#write(f, value);
  }

  takeBack() {
    for (const {field, start} of this.dirty.values()) this.#write(field, start);
  }

  #write(field: Field, value: unknown) {
    const dirty = this.dirty.get(field.path);
    this.dirty.set(field.path, {field, value, start: dirty ? dirty.start : field.read(this.entry)});
    field.write(this.entry, value);
  }

  commit() {
    if (!this.dirty.size) return;
    this.dirty.clear();
    this.save(this.entry);
  }

  startOf(edited: Entry): Entry {
    return undoEdits(this.refused.get(edited) ?? [], this.bases.get(edited)!);
  }

  save(edited: Entry) {
    const after = copy(edited);
    const before = keepStart(this.startOf(edited), after, this.bases.get(edited)!);
    this.bases.set(edited, after);
    if (!same(before, after)) this.autosave.save(before, after);
    else if (edited === this.entry && !same(after, this.shown)) void this.refresh();
  }
}

async function run(seed: number, {refusals, losses}: {refusals: boolean; losses: boolean}) {
  const r = random(seed);
  const log: string[] = [];
  let count = 0;
  function newText(by: string) {
    return `${by}${++count}${r.chance(0.3) ? '\u00e9' : ''}`;
  }
  function rich(text: string): Rich {
    return {spans: [{text, ws: 'en'}]};
  }
  function newSense(by: string): Sense {
    return {
      id: `s${++count}`, gloss: {en: newText(by)}, definition: {en: rich(newText(by))},
      exampleSentences: [{id: `x${++count}`, sentence: {seh: rich(newText(by))}}],
    };
  }
  const backend = new Backend({id: 'e', lexemeForm: {seh: 'r-lexeme'}, note: {}, senses: [newSense('r'), newSense('r'), newSense('r')]});

  /** Saves run in order, everything else when it happens to. */
  let queue: (() => void)[] = [];
  let answers: (() => void)[] = [];
  let events = 0;
  let lost = false;
  const reported = new Set<string>();
  const falseAlarms: string[] = [];
  const typed = new Map<string, {path: string; replaced: boolean}>();

  function report(texts: string[]) {
    log.push(`reported ${texts.join()}`);
    for (const text of texts.map((t) => t.normalize('NFD'))) {
      reported.add(text);
      if (fieldsOf(backend.entry).some((f) => textOf(f.read(backend.entry)).normalize('NFD') === text)) falseAlarms.push(text);
    }
    return () => {
      log.push(`taken back ${texts.join()}`);
      for (const text of texts) reported.delete(text.normalize('NFD'));
    };
  }
  let stop!: () => void;
  let screen!: Screen;
  function openPage() {
    stop = $effect.root(() => {
      function load() {
        return new Promise<Entry>((resolve) => {
          if (lost) return; // Blazor never settles it
          answers.push(() => {
            const result = copy(backend.entry);
            log.push('loaded');
            answers.push(() => resolve(result));
          });
        });
      }
      const autosave = new Autosave<Entry>({
        storageKey: () => 'random',
        load,
        save: (before, after) => new Promise((resolve, reject) => {
          if (lost) return;
          queue.push(() => {
            if (refusals && r.chance(0.1)) {
              log.push('refused');
              answers.push(() => reject(new Error('refused')));
              return;
            }
            try {
              backend.update(copy(before), copy(after));
            } catch (error) {
              answers.push(() => reject(error instanceof Error ? error : new Error(String(error))));
              return;
            }
            log.push(`saved ${backend.written.slice(-1).map((w) => `${w.path}=${w.text}`).join()}`);
            events++;
            const result = copy(backend.entry);
            answers.push(() => resolve(result));
          });
        }),
        onNotSaved: (_, texts) => report(texts),
      });
      screen = new Screen(autosave, load, report);
      autosave.onSettled(() => void screen.refresh());
      autosave.onRefused((edit) => {
        if (screen.entry) screen.refused.set(screen.entry, [...screen.refused.get(screen.entry) ?? [], edit]);
      });
    });
    flushSync();
    screen.autosave.start();
    void screen.open();
  }

  async function flush() {
    for (let i = 0; i < 12; i++) await Promise.resolve();
    await tick();
    for (let i = 0; i < 12; i++) await Promise.resolve();
  }
  function runOne(list: (() => void)[], first = false) {
    if (list.length) list.splice(first ? 0 : r.int(list.length), 1)[0]();
  }
  async function settle() {
    for (let i = 0; i < 400 && (queue.length || answers.length || events); i++) {
      runOne(queue, true);
      runOne(answers, true);
      if (events) {
        events = 0;
        void screen.refresh();
      }
      await flush();
    }
  }
  function lose() {
    lost = true;
    // Each may have arrived; no answer comes back
    queue = queue.filter(() => r.chance(0.5));
    answers = [];
    connection('lost');
  }

  openPage();
  await settle();
  for (let step = 0; step < steps; step++) {
    const action = r.int(20);
    if (action < 5) {
      if (screen.entry) {
        const f = r.pick(fieldsOf(screen.entry));
        const open = [...screen.dirty.keys()][0];
        if (open && open !== f.path) screen.commit(); // leaving a field saves it
        const text = r.chance(0.08) ? '' : newText('t');
        for (const t of typed.values()) if (t.path === f.path) t.replaced = true;
        if (text) typed.set(text.normalize('NFD'), {path: f.path, replaced: false});
        log.push(`type ${f.path}=${text}`);
        screen.type(f, text);
      }
    } else if (action === 5) {
      if (screen.entry && screen.dirty.size) {
        for (const t of typed.values()) if (screen.dirty.has(t.path)) t.replaced = true;
        log.push('take back');
        screen.takeBack();
      }
    } else if (action < 8) {
      if (screen.entry && screen.dirty.size) {
        log.push('commit');
        screen.commit();
      }
    } else if (action < 11) {
      runOne(queue, true);
    } else if (action < 14) {
      runOne(answers);
    } else if (action === 14 && events && !lost) {
      events = 0;
      void screen.refresh();
    } else if (action === 15) { // somebody else
      const before = copy(backend.entry);
      const after = copy(before);
      const what = r.int(5);
      if (what === 0) after.senses.splice(r.int(4), 0, newSense('r'));
      else if (what === 1 && after.senses.length > 1) after.senses.splice(r.int(after.senses.length), 1);
      else if (what === 2) after.senses.reverse();
      else {
        const typedIn = fieldsOf(after).filter((f) => screen.dirty.has(f.path));
        const f = r.pick(typedIn.length && r.chance(0.5) ? typedIn : fieldsOf(after));
        const text = newText('r');
        f.write(after, f.kind === 'plain' ? text : rich(text));
      }
      const writtenBefore = backend.written.length;
      backend.update(before, after);
      log.push(`elsewhere ${what} ${backend.written.slice(writtenBefore).map((w) => `${w.path}=${w.text}`).join()}`);
      backend.written.length = writtenBefore;
      events++;
    } else if (action === 16 && losses && !lost && r.chance(0.5)) {
      log.push('connection lost');
      screen.commit(); // onLeaving
      lose();
    } else if (action === 17 && lost) {
      log.push('connection restored');
      lost = false;
      connection('restored');
      void screen.refresh();
    } else if (action === 18 && losses && r.chance(0.3)) {
      log.push('reload');
      screen.commit(); // onLeaving
      screen.closed = true;
      stop();
      lose();
      while (queue.length) runOne(queue, true); // opening a project waits for the running saves
      await flush();
      lost = false;
      connection('restored');
      answers = [];
      openPage();
    } else if (action === 19 && screen.entry?.senses.length) { // add, delete or move a sense
      screen.commit();
      const {senses} = screen.entry;
      const what = r.int(3);
      if (what === 0) {
        const sense = newSense('t');
        for (const f of fieldsOf({...screen.entry, senses: [sense]}).slice(2)) {
          const text = textOf(f.read({...screen.entry, senses: [sense]}));
          if (text) typed.set(text.normalize('NFD'), {path: f.path, replaced: false});
        }
        senses.push(sense);
        log.push(`add ${sense.id}`);
      } else if (what === 1) {
        const [gone] = senses.splice(r.int(senses.length), 1);
        for (const t of typed.values()) if (t.path.startsWith(gone.id) || gone.exampleSentences.some((x) => t.path.startsWith(x.id))) t.replaced = true;
        log.push(`delete ${gone.id}`);
      } else {
        senses.push(senses.shift()!);
        log.push('reorder');
      }
      screen.save(screen.entry);
    }
    await flush();
  }
  if (lost) {
    lost = false;
    connection('restored');
    void screen.refresh();
    await flush();
  }
  screen.commit();
  await flush();
  await settle();
  events = 1;
  await settle();

  const problems: string[] = [];
  for (const [text, {path, replaced}] of typed) {
    if (!replaced && !backend.history.has(text) && !backend.onDeleted.has(text) && !reported.has(text)) problems.push(`lost ${path}=${text}`);
  }
  for (const {path, text} of backend.written) {
    if (text && typed.get(text)?.path !== path) problems.push(`wrote back ${path}=${text}`);
  }
  if (falseAlarms.length && process.env.RANDOM_ALARMS) problems.push(`said not saved, but it was: ${falseAlarms.join()}`);
  if (screen.autosave.hasUnsaved('e')) problems.push('still unsaved');
  const shownTexts = JSON.stringify(fieldsOf(screen.entry).map((f) => [f.path, textOf(f.read(screen.entry)).normalize('NFD')]));
  const storedTexts = JSON.stringify(fieldsOf(backend.entry).map((f) => [f.path, textOf(f.read(backend.entry)).normalize('NFD')]));
  if (shownTexts !== storedTexts) problems.push(`the screen differs: ${shownTexts} ${storedTexts}`);
  screen.closed = true;
  stop();
  return {problems, log};
}

describe('Autosave with random edits', () => {
  beforeEach(() => {
    sessionStorage.clear();
    vi.spyOn(console, 'error').mockImplementation(() => {});
    vi.spyOn(console, 'warn').mockImplementation(() => {});
  });
  afterEach(() => {
    connection('restored');
    vi.restoreAllMocks();
  });

  it.each([
    ['answers come late and others edit too', {refusals: false, losses: false}],
    ['some saves are refused', {refusals: true, losses: false}],
    ['the connection drops and the page reloads', {refusals: false, losses: true}],
    ['all of it happens', {refusals: true, losses: true}],
  ])('loses and reverts nothing when %s', async (_, options) => {
    const failed: string[] = [];
    for (let seed = 1; seed <= runs; seed++) {
      sessionStorage.clear();
      const {problems, log} = await run(seed, options);
      if (problems.length) failed.push(`seed ${seed}: ${problems.join('; ')}${process.env.RANDOM_LOG ? `\n  ${log.join('\n  ')}` : ''}`);
    }
    expect(`${failed.length} of ${runs}\n${failed.slice(0, Number(process.env.RANDOM_SHOW ?? 5)).join('\n')}`).toBe(`0 of ${runs}\n`);
  }, 60_000);
});
