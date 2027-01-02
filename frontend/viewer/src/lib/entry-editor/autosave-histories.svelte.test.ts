import {flushSync} from 'svelte';
import {afterEach, expect, it, onTestFinished, vi} from 'vitest';

import {Autosave} from './autosave.svelte';

/**
 * Whole histories of failures, refusals, loads and closed pages in any order, without a last reload or a restored connection
 * that would tidy up. Every typed text has to be saved, shown to copy, replaced by the user, or counted as interrupted.
 */
const RUNS = Number(process.env.RANDOM_RUNS ?? 3000);
const FIRST_SEED = Number(process.env.RANDOM_SEED ?? 1);
const STEPS = 25;
const FIELDS = ['gloss', 'lexeme'] as const;

class SimulatedFailure extends Error {}

type Word = {id: string; gloss: string; lexeme: string};

function random(seed: number) {
  function next() { // mulberry32
    seed = (seed + 0x6d2b79f5) | 0;
    let t = Math.imul(seed ^ (seed >>> 15), 1 | seed);
    t = (t + Math.imul(t ^ (t >>> 7), 61 | t)) ^ t;
    return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
  }
  return {chance: (p: number) => next() < p, pick: <T>(list: readonly T[]): T => list[Math.floor(next() * list.length)]};
}

function connection(state: 'lost' | 'restored') {
  window.dispatchEvent(new Event(`fwlite-connection-${state}`));
}

const settle = () => new Promise(resolve => setImmediate(resolve));

function take<T>(list: T[], item: T): T {
  list.splice(list.indexOf(item), 1);
  return item;
}

async function run(seed: number): Promise<string[]> {
  const {chance, pick} = random(seed);
  const log: string[] = [];
  let stored: Word = {id: 'word', gloss: '', lexeme: ''};
  let shown = stored;
  let lost = false;
  /** Saves and loads that the backend hasn't begun; it takes them in order, and the answers can come in any order. */
  let calls: (() => void)[] = [];
  let answers: (() => void)[] = [];
  const typed = new Map<string, {field: string; replaced: boolean}>();
  const kept = new Set<string>();
  /** Shown by the open page, which nobody can have read when it closes at once */
  const unread = new Set<string>();
  const forgetUnread = () => {
    unread.forEach(text => kept.delete(text));
    unread.clear();
  };
  let autosave!: Autosave<Word>;
  let close!: () => void;

  let unanswered: ((error: Error) => void)[] = [];
  function rejectAll() {
    unanswered.forEach(reject => reject(new SimulatedFailure()));
    unanswered = [];
  }
  function call<T>(action: () => T): Promise<T> {
    return new Promise((resolve, reject) => {
      unanswered.push(reject);
      calls.push(() => {
        try {
          const result = action();
          answers.push(() => resolve(result));
        } catch (error) {
          answers.push(() => reject(error instanceof Error ? error : new Error(String(error))));
        }
      });
    });
  }
  function save(before: Word, after: Word, onlyIfUnchanged: boolean): Word | undefined {
    if (chance(0.2)) {
      log.push('a save fails');
      throw new SimulatedFailure();
    }
    const changed = FIELDS.filter(field => before[field] !== after[field]);
    if (onlyIfUnchanged && changed.some(field => ![before[field], after[field]].includes(stored[field]))) {
      log.push('a save is refused');
      return undefined;
    }
    for (const field of changed) {
      kept.add(after[field]);
      unread.delete(after[field]);
    }
    log.push(`saved ${changed.map(field => after[field]).join()}`);
    return stored = {...stored, ...Object.fromEntries(changed.map(field => [field, after[field]]))};
  }
  function open() {
    close = $effect.root(() => {
      autosave = new Autosave<Word>({
        storageKey: () => 'histories',
        load: () => call(() => {
          if (chance(0.1)) {
            log.push('a load fails');
            throw new SimulatedFailure();
          }
          return stored;
        }),
        save: (before, after, onlyIfUnchanged) => call(() => save(before, after, onlyIfUnchanged)),
        onNotSaved: (_, texts) => {
          log.push(`shown ${texts.join()}`);
          for (const text of texts.filter(text => !kept.has(text))) {
            kept.add(text);
            unread.add(text);
          }
        },
      });
    });
    flushSync(); // so that it listens for the connection
    autosave.start();
    shown = autosave.withUnsaved('word', stored)!;
  }
  function lose() {
    if (chance(0.5)) while (calls.length) calls.shift()!(); // they arrived
    [calls, answers] = [[], []];
    if (!lost) connection('lost');
    lost = true;
  }
  function restore() {
    lost = false;
    connection('restored');
  }

  open();
  for (let step = 0; step < STEPS; step++) {
    switch (pick(['type', 'type', 'type', 'elsewhere', 'call', 'call', 'call', 'answer', 'answer', 'answer', 'refresh', 'connection', 'reload', 'leave'])) {
      case 'type': {
        const field = pick(FIELDS);
        const after = {...shown, [field]: `typed${step}`};
        const onlyIfUnchanged = chance(0.5);
        for (const text of typed.values()) if (text.field === field) text.replaced = true;
        typed.set(after[field], {field, replaced: false});
        log.push(`type ${after[field]} in ${field}${onlyIfUnchanged ? ', only if unchanged' : ''}`);
        autosave.save(shown, after, {onlyIfUnchanged});
        shown = after;
        break;
      }
      case 'elsewhere': {
        const field = pick(FIELDS);
        stored = {...stored, [field]: `elsewhere${step}`};
        log.push(`elsewhere${step} in ${field}`);
        break;
      }
      case 'call': calls.shift()?.(); break;
      case 'answer': if (answers.length) take(answers, pick(answers))(); break;
      case 'refresh': shown = autosave.withUnsaved('word', stored)!; break;
      case 'connection':
        if (!chance(0.4)) break;
        log.push(lost ? 'connection restored' : 'connection lost');
        if (lost) restore();
        else lose();
        break;
      case 'leave': { // the page says that it closes, and its calls fail at once
        if (!chance(0.3) || lost) break;
        log.push('the page closes');
        window.dispatchEvent(new Event('pagehide'));
        if (chance(0.3)) { // text that is only sent then
          const after = {...shown, gloss: `typed${step}`};
          for (const text of typed.values()) if (text.field === 'gloss') text.replaced = true;
          typed.set(after.gloss, {field: 'gloss', replaced: false});
          log.push(`type ${after.gloss} in gloss`);
          autosave.save(shown, after);
          shown = after;
        }
        if (chance(0.5)) while (calls.length) calls.shift()!();
        while (unanswered.length) {
          [calls, answers] = [[], []];
          rejectAll();
          await settle();
        }
        if (chance(0.3)) {
          log.push('it is shown again');
          window.dispatchEvent(new Event('pageshow'));
          break;
        }
        close();
        forgetUnread();
        open();
        break;
      }
      case 'reload':
        if (!chance(0.3)) break;
        log.push('reload');
        close();
        lose();
        await settle();
        unread.clear(); // it reloads by itself, once the connection is back
        restore();
        open();
        break;
    }
    if (chance(0.7)) await settle();
  }
  await settle();
  for (let i = 0; i < 200 && (calls.length || answers.length); i++) {
    calls.shift()?.();
    if (answers.length) take(answers, pick(answers))();
    await settle();
  }
  const problems = [...typed].filter(([text, {replaced}]) => !replaced && !kept.has(text) && !autosave.interrupted).map(([text]) => `lost ${text}`);
  if (autosave.hasUnsaved('word') && !autosave.interrupted) problems.push('kept without a word');
  close();
  return problems.length ? [`seed ${seed}: ${problems.join('; ')}\n  ${log.join('\n  ')}`] : [];
}

afterEach(() => {
  connection('restored');
  sessionStorage.clear();
  vi.restoreAllMocks();
});

it('forgets no typed text, whatever fails, is refused or closes in between', async () => {
  vi.spyOn(console, 'error').mockImplementation(() => {});
  const unexpected: string[] = [];
  const listeners = process.listeners('unhandledRejection');
  process.removeAllListeners('unhandledRejection');
  onTestFinished(() => listeners.forEach(listener => process.on('unhandledRejection', listener)));
  process.on('unhandledRejection', (error) => { // the app shows those
    if (!(error instanceof SimulatedFailure)) unexpected.push(String(error));
  });
  const failed: string[] = [];
  for (let seed = FIRST_SEED; seed < FIRST_SEED + RUNS; seed++) {
    sessionStorage.clear();
    failed.push(...await run(seed));
  }
  expect(`${failed.length} of ${RUNS}\n${failed.slice(0, 3).join('\n')}`).toBe(`0 of ${RUNS}\n`);
  expect(unexpected).toEqual([]);
}, 60_000);
