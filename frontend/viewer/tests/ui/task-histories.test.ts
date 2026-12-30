import {expect, test, type Page} from '@playwright/test';

/**
 * Whole histories at random: one person fills in the meanings of a word in a task, while another writes in the same
 * ones, and the backend freezes or is killed. Every text is unique, so at the end each one can be looked for.
 */
const HISTORIES = 8;
const STEPS = 16;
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
    const save: typeof updateEntry = async (before, after) => {
      const current = structuredClone((await getEntry(after.id))!);
      for (const sense of current.senses) {
        const [old, edited] = [before, after].map(({senses}) => senses.find(({id}) => id === sense.id)!);
        for (const field of ['gloss', 'definition'] as const) {
          if (JSON.stringify(old[field]) !== JSON.stringify(edited[field])) Object.assign(sense[field], edited[field]);
        }
      }
      return updateEntry(before, current);
    };
    let waiting: {go: () => void, kill: () => void}[] | undefined;
    const call = <T>(action: () => Promise<T>) => new Promise<T>((resolve, reject) => {
      const go = () => void action().then(resolve, reject);
      // The backend may have done it, but the answer never comes
      if (waiting) waiting.push({go, kill: () => void (Math.random() < .5 && action())});
      else go();
    });
    api.getEntry = (id) => call(() => getEntry(id));
    api.updateEntry = (before, after) => call(() => save(before, after));
    Object.assign(window, {backend: {
      getEntry, save,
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

for (let seed = 1; seed <= HISTORIES; seed++) {
  test(`two people, a frozen and a killed backend: no text of a task is lost (${seed})`, async ({page}) => {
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
    const definitions = () => page.evaluate(async (id) => {
      const {backend} = window as unknown as {backend: Pick<typeof window.__PLAYWRIGHT_UTILS__.demoApi, 'getEntry'>};
      return (await backend.getEntry(id))!.senses.map(({definition}) => definition.en?.spans.map(({text}) => text).join('') ?? '');
    }, id);
    const isOpen = () => dialog.getByText(HEADWORD).isVisible();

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
        await next.click();
      },
      skip: async () => {
        if (!await isOpen()) return false;
        await dialog.getByRole('button', {name: 'Skip'}).click();
      },
      'hide the page': async () => page.evaluate(() => void window.dispatchEvent(new Event('pagehide'))),
      'close or open': async () => {
        if (await dialog.isVisible()) await dialog.getByRole('button', {name: 'Close'}).last().click();
        await expect(dialog).toBeHidden();
        const row = page.getByRole('row', {name: HEADWORD});
        if (isFrozen || !await row.isVisible()) return;
        await row.click();
        await expect(dialog).toBeVisible();
      },
      'they write': async () => {
        if (isFrozen) return false;
        const text = `theirs${++count}.`;
        const replaced = await page.evaluate(async ({id, meaning, text}) => {
          const {backend} = window as unknown as {backend: {getEntry: typeof window.__PLAYWRIGHT_UTILS__.demoApi.getEntry, save: typeof window.__PLAYWRIGHT_UTILS__.demoApi.updateEntry}};
          const before = (await backend.getEntry(id))!;
          const after = structuredClone(before);
          const old = before.senses[meaning].definition.en?.spans.map(({text}) => text).join('') ?? '';
          after.senses[meaning].definition.en = {spans: [{text, ws: 'en'}]};
          await backend.save(before, after);
          return old;
        }, {id, meaning: Math.floor(random() * 3), text});
        for (const texts of [mine, theirs]) for (const old of texts) if (replaced.includes(old)) texts.delete(old);
        theirs.add(text);
        return `${replaced} -> ${text}`;
      },
      freeze: async () => {
        isFrozen = true;
        await backend('freeze');
      },
      wake: async () => {
        isFrozen = false;
        await backend('wake');
      },
      kill: async () => {
        isFrozen = false;
        await backend('kill');
        await settle();
        await page.evaluate(() => void window.dispatchEvent(new Event('fwlite-connection-restored')));
      },
    };

    await steps['close or open']();
    for (let i = 0; i < STEPS; i++) {
      const name = pick([...Object.keys(steps), 'type', 'type', 'next', 'they write']);
      const what = await steps[name]();
      if (what !== false) log.push(`${name} ${what ?? ''}`);
      if (random() < .7) await settle();
    }
    await steps.wake();
    await settle();
    if (await dialog.isVisible()) await steps['close or open']();
    await settle();

    const saved = (await definitions()).join();
    // Offered to copy, or waiting for when the word is opened again
    const offered = (await page.locator('[data-sonner-toast]').allTextContents()).join()
      + await page.evaluate(() => JSON.stringify(sessionStorage) + JSON.stringify(localStorage));
    const lost = [...[...theirs].filter(text => !saved.includes(text)), ...[...mine].filter(text => !(saved + offered).includes(text))];
    expect(lost, log.join('\n')).toEqual([]);
  });
}
