import {expect, test, type Page} from '@playwright/test';

/**
 * Whole histories at random: one person fills in the meanings of a word in a task, while another writes in the same
 * ones, and the backend freezes or is killed. Every text is unique, so at the end each one can be looked for.
 */
/** Of the first 16, a word that compared only on the screen lost text in 3, 7, 8, 9 and 11 */
const HISTORIES = [3, 8, 11];
const STEPS = 20;
const HEADWORD = '!!histories';

/** Mulberry32 */
function randomFrom(seed: number) {
  return () => {
    seed = seed + 0x6D2B79F5 | 0;
    let t = Math.imul(seed ^ seed >>> 15, 1 | seed);
    t = t + Math.imul(t ^ t >>> 7, 61 | t) ^ t;
    return ((t ^ t >>> 14) >>> 0) / 4294967296;
  };
}

/** A word with three meanings, and a backend that saves only what an edit changed and can be frozen */
async function prepare(page: Page): Promise<string> {
  await page.goto('/testing/project-view/tasks?taskId=sense-no-definition-en');
  await page.waitForFunction(() => window.__PLAYWRIGHT_UTILS__?.demoApi);
  return page.evaluate(async (headword) => {
    const api = window.__PLAYWRIGHT_UTILS__.demoApi;
    const id = crypto.randomUUID();
    await api.createEntry({
      id, lexemeForm: {seh: headword}, citationForm: {}, note: {}, literalMeaning: {},
      senses: Array.from({length: 3}, () => (
        {id: crypto.randomUUID(), entryId: id, gloss: {en: 'house'}, definition: {}, semanticDomains: [], exampleSentences: [], pictures: []}
      )),
      components: [], complexForms: [], complexFormTypes: [], variantOf: [], variants: [], publishIn: [],
    } as unknown as Parameters<typeof api.createEntry>[0], {includeComplexFormsAndComponents: true, autoAddMainPublication: false});

    const [getEntry, updateEntry] = [api.getEntry.bind(api), api.updateEntry.bind(api)];
    const apply: typeof updateEntry = async (before, after) => {
      const current = structuredClone((await getEntry(after.id))!);
      for (const sense of current.senses) {
        const [old, edited] = [before, after].map(({senses}) => senses.find(({id}) => id === sense.id)!);
        for (const field of ['gloss', 'definition'] as const) {
          if (JSON.stringify(old[field]) !== JSON.stringify(edited[field])) Object.assign(sense[field], edited[field]);
        }
      }
      return updateEntry(before, current);
    };
    /** Nothing, if it would replace something else than `before` has */
    const applyIfUnchanged: typeof api.updateEntryIfUnchanged = async (before, after) => {
      const current = (await getEntry(after.id))!;
      const isReplaced = current.senses.some((sense) => {
        const [old, edited] = [before, after].map(({senses}) => senses.find(({id}) => id === sense.id)!);
        const text = ({definition}: typeof sense) => definition.en?.spans.map(({text}) => text).join('') ?? '';
        return text(old) !== text(edited) && ![text(old), text(edited)].includes(text(sense));
      });
      return isReplaced ? undefined : apply(before, after);
    };
    // One after the other
    let last: Promise<unknown> = Promise.resolve();
    const inTurn = <T>(action: () => Promise<T>) => {
      const result = last.then(action);
      last = result.catch(() => {});
      return result;
    };
    let waiting: {go: () => void, kill: () => void}[] | undefined;
    const call = <T>(action: () => Promise<T>) => new Promise<T>((resolve, reject) => {
      const go = () => void action().then(resolve, reject);
      // The backend may have done it, but the answer never comes
      if (waiting) waiting.push({go, kill: () => void (Math.random() < .5 && action())});
      else go();
    });
    api.getEntry = (id) => call(() => getEntry(id));
    const writeNow = async (meaning: number, text: string) => {
      const before = (await getEntry(id))!;
      const after = structuredClone(before);
      after.senses[meaning].definition.en = {spans: text ? [{text, ws: 'en'}] : []};
      await apply(before, after);
      return before.senses[meaning].definition.en?.spans.map(({text}) => text).join('') ?? '';
    };
    /** The worst moment: the other person writes the same text just before it is saved */
    const justBefore: {replaced: string, text: string}[] = [];
    const meddle = async (before: Parameters<typeof updateEntry>[0], after: typeof before) => {
      const meaning = after.senses.findIndex(({definition}, i) => JSON.stringify(definition) !== JSON.stringify(before.senses[i]?.definition));
      if (meaning < 0 || Math.random() > .3) return;
      const text = `theirs${justBefore.length}-just-before.`;
      justBefore.push({replaced: await writeNow(meaning, text), text});
    };
    api.updateEntry = (before, after) => call(() => inTurn(async () => {
      await meddle(before, after);
      return apply(before, after);
    }));
    api.updateEntryIfUnchanged = (before, after) => call(() => inTurn(async () => {
      await meddle(before, after);
      return applyIfUnchanged(before, after);
    }));
    Object.assign(window, {backend: {
      getEntry,
      /** The other person replaces a definition, and it says which */
      write: (meaning: number, text: string) => inTurn(() => writeNow(meaning, text)),
      justBefore,
      freeze: () => (waiting ??= []),
      wake: () => {
        const calls = waiting ?? [];
        waiting = undefined;
        calls.forEach(({go}) => go());
      },
      kill: () => {
        window.dispatchEvent(new Event('fwlite-connection-lost'));
        const calls = waiting ?? [];
        waiting = undefined;
        calls.forEach(({kill}) => kill());
      },
    }});
    return id;
  }, HEADWORD);
}

for (const seed of HISTORIES) {
  test(`two people, a frozen and a killed backend: no text of a task is lost (${seed})`, async ({page}) => {
    test.setTimeout(90_000);
    const random = randomFrom(seed);
    const pick = <T>(items: T[]) => items[Math.floor(random() * items.length)];
    // The page needs the same luck each time
    await page.addInitScript(`{let i = ${seed}; Math.random = () => (i = i * 16807 % 2147483647) / 2147483647}`);
    const id = await prepare(page);
    const dialog = page.getByRole('dialog');
    const field = dialog.locator('[data-field-id="definition"]').getByRole('textbox').first();
    const log: string[] = [];
    const [mine, theirs] = [new Set<string>(), new Set<string>()];
    let count = 0;
    let isFrozen = false;

    const backend = (name: 'freeze' | 'wake' | 'kill') => page.evaluate((name) => (window as unknown as {backend: Record<string, () => void>}).backend[name](), name);
    const settle = () => page.waitForTimeout(150);
    /** The demo takes 300 ms for each answer, and the list waits before it asks */
    const answered = () => page.waitForTimeout(1000);
    const definitions = () => page.evaluate(async (id) => {
      const {backend} = window as unknown as {backend: Pick<typeof window.__PLAYWRIGHT_UTILS__.demoApi, 'getEntry'>};
      return (await backend.getEntry(id))!.senses.map(({definition}) => definition.en?.spans.map(({text}) => text).join('') ?? '');
    }, id);
    const isOpen = () => dialog.getByText(HEADWORD).isVisible();

    const replacedLater: string[] = [];
    /** They know what they replace */
    const theyWrote = (replaced: string, text: string) => {
      replacedLater.push(...replaced.match(/theirs\d+-just-before\./g) ?? []);
      for (const texts of [mine, theirs]) for (const old of texts) if (replaced.includes(old)) texts.delete(old);
      if (text) theirs.add(text);
    };

    const steps: Record<string, () => Promise<string | false | void>> = {
      type: async () => {
        if (!await isOpen()) return false;
        const text = `mine${++count}.`;
        await field.press('End');
        await field.pressSequentially(text);
        mine.add(text);
        return text;
      },
      next: async () => {
        const next = dialog.getByRole('button', {name: 'Next'});
        if (!await isOpen() || !await next.isEnabled()) return false;
        await next.press('Enter'); // a message can cover it
      },
      skip: async () => {
        if (!await isOpen()) return false;
        await dialog.getByRole('button', {name: 'Skip'}).press('Enter');
      },
      'hide the page': async () => page.evaluate(() => void window.dispatchEvent(new Event('pagehide'))),
      close: async () => {
        if (!await dialog.isVisible()) return false;
        await dialog.getByRole('button', {name: 'Close'}).last().press('Enter');
        await expect(dialog).toBeHidden();
      },
      open: async () => {
        if (await isOpen()) return false;
        await steps.close(); // another word follows the last meaning
        const row = page.getByRole('row', {name: HEADWORD});
        if (!await row.isVisible()) return false;
        await row.click();
        await expect(dialog).toBeVisible();
      },
      // At any moment: while something is being saved, before anybody here can know of it, and while the backend is frozen
      'they write': async () => {
        const text = random() < .3 ? '' : `theirs${++count}.`;
        const replaced = await page.evaluate(({meaning, text}) => {
          return (window as unknown as {backend: {write: (meaning: number, text: string) => Promise<string>}}).backend.write(meaning, text);
        }, {meaning: Math.floor(random() * 3), text});
        theyWrote(replaced, text);
        return `${replaced} -> ${text}`;
      },
      freeze: async () => {
        if (isFrozen) return false;
        isFrozen = true;
        await backend('freeze');
      },
      wake: async () => {
        if (!isFrozen) return false;
        isFrozen = false;
        await backend('wake');
      },
      kill: async () => {
        isFrozen = false;
        await backend('kill');
        await settle();
        await page.evaluate(() => void window.dispatchEvent(new Event('fwlite-connection-restored')));
        await answered();
      },
    };

    await steps.open();
    for (let i = 0; log.length < STEPS && i < 5 * STEPS; i++) {
      const name = pick([...Object.keys(steps), 'type', 'type', 'type', 'next', 'next', 'open', 'open', 'they write', 'they write']);
      const what = await steps[name]();
      if (what === false) continue;
      log.push(`${name} ${what ?? ''}`);
      await settle();
    }
    await steps.wake();
    await answered();
    await steps.close();
    await answered();

    const justBefore = await page.evaluate(() => (window as unknown as {backend: {justBefore: {replaced: string, text: string}[]}}).backend.justBefore);
    for (const {text} of justBefore) theyWrote('', text);
    for (const {replaced} of justBefore) theyWrote(replaced, '');
    for (const text of replacedLater) theirs.delete(text);
    log.push(`just before a save: ${JSON.stringify(justBefore)}`);

    const saved = (await definitions()).join();
    // Offered to copy, or waiting for when the word is opened again
    const offered = (await page.locator('[data-sonner-toast]').allTextContents()).join()
      + await page.evaluate(() => JSON.stringify(sessionStorage) + JSON.stringify(localStorage));
    const lost = [...[...theirs].filter(text => !saved.includes(text)), ...[...mine].filter(text => !(saved + offered).includes(text))];
    expect(lost, log.join('\n')).toEqual([]);
  });
}
