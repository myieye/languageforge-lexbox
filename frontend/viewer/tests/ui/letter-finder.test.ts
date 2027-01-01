import {expect, test, type Page} from '@playwright/test';

import type {IEntry, IIndexQueryOptions} from '$lib/dotnet-types';
import {DemoProjectPage} from './demo-project.page';

const PHONE = {width: 375, height: 740};

let projectPage: DemoProjectPage;
let page: Page;

const finder = () => page.getByRole('button', {name: /^Go to letter/});
const grid = () => page.getByRole('toolbar', {name: 'Go to letter'});
const letter = (name: string) => grid().getByRole('button', {name, exact: true});

async function openGrid(): Promise<void> {
  await finder().click();
  await expect(grid()).toBeVisible();
}

async function goTo(name: string): Promise<void> {
  await openGrid();
  await letter(name).click();
  await expect(grid()).toHaveCount(0);
}

test.beforeEach(async ({page: testPage}) => {
  page = testPage;
  projectPage = new DemoProjectPage(page);
  await projectPage.goto();
  await expect(finder()).toBeVisible();
});

/**
 * The headword and top of the first row that is wholly in view, measured from the top of the list.
 * Waits for a loaded one: until the browser reports a scroll, which WebKit in CI can take over 300 ms for,
 * the list still has the rows it had before, all of them out of view and none a skeleton.
 */
async function firstRow(): Promise<{headword: string, top: number}> {
  let row: Awaited<ReturnType<typeof firstRowNow>>;
  await expect.poll(async () => (row = await firstRowNow())?.headword).toBeTruthy();
  return row!;
}

async function firstRowNow(): Promise<{headword: string, top: number} | undefined> {
  return await projectPage.entriesList.vlist.evaluate(list => {
    const listTop = list.getBoundingClientRect().top;
    const rows = [...list.querySelectorAll('[role="row"]')]
      .map(row => ({headword: row.querySelector('h2')?.textContent?.trim() ?? '', top: row.getBoundingClientRect().top - listTop}))
      .sort((a, b) => a.top - b.top);
    return rows.find(({top}) => top >= -1);
  });
}

async function expectAtFirstWordOf(name: string): Promise<void> {
  const entry = await page.evaluate(async initial => {
    const api = window.__PLAYWRIGHT_UTILS__.demoApi;
    const entries = await api.getEntries({
      offset: 0, count: 100000, order: {field: 'Headword' as never, writingSystem: 'default', ascending: true},
    });
    const headword = (e: IEntry) => e.citationForm.seh || e.lexemeForm.seh || '';
    return headword(entries.find(e => headword(e).localeCompare(initial, 'seh', {sensitivity: 'base'}) >= 0)!);
  }, name);
  await projectPage.entriesList.waitForSkeletonsToResolve();
  await expect.poll(async () => (await firstRow()).headword).toContain(entry);
  expect((await firstRow()).top).toBeLessThan(10);
  await expect(finder()).toHaveAccessibleName(`Go to letter, now at ${name}`);
}

test('jumps to the first word of a letter, keeps every word and leaves the selection alone', async () => {
  await projectPage.entriesList.entryRows.nth(2).click();
  const selected = await page.evaluate(() => new URLSearchParams(location.search).get('entryId'));
  const first = await firstRow();

  for (const name of ['N', 'C', 'T']) {
    await goTo(name);
    await expectAtFirstWordOf(name);
  }

  expect(await page.evaluate(() => new URLSearchParams(location.search).get('entryId'))).toBe(selected);
  await projectPage.entriesList.showSelectedButton.click();
  await expect(projectPage.entriesList.selectedEntry).toBeVisible();
  await projectPage.entriesList.scrollToPixels(0);
  await expect.poll(async () => (await firstRow()).headword).toBe(first.headword);
});

test('the button and the grid say where the list is', async () => {
  const first = await finder().getAttribute('aria-label');
  await projectPage.entriesList.scrollToPercent(0.5);
  await projectPage.entriesList.waitForSkeletonsToResolve();
  await expect(finder()).not.toHaveAttribute('aria-label', first!);
  const {headword} = await firstRow();
  const current = (await finder().innerText()).trim();
  expect(headword.localeCompare(current, 'seh', {sensitivity: 'base'})).toBeGreaterThanOrEqual(0);

  await openGrid();
  await expect(grid().locator('[aria-current]')).toHaveCount(1);
  await expect(letter(current)).toHaveAttribute('aria-current', 'location');
  await expect(letter(current)).toBeFocused();
  // also after a jump to a letter near the end, whose words can't reach the top of the list
  const last = (await grid().getByRole('button').last().getAttribute('aria-label'))!;
  await letter(last).click();
  await expect(finder()).toHaveAccessibleName(`Go to letter, now at ${last}`);
  await projectPage.entriesList.waitForSkeletonsToResolve();
  await expect(finder()).toHaveAccessibleName(`Go to letter, now at ${last}`);
  await projectPage.entriesList.scrollToPixels(0);
  await expect(finder()).toHaveAttribute('aria-label', first!);
});

test('closing the grid leaves the list where it is', async () => {
  await projectPage.entriesList.scrollToPercent(0.5);
  await projectPage.entriesList.waitForSkeletonsToResolve();
  const before = await firstRow();
  await openGrid();
  await page.keyboard.press('Escape');
  await expect(grid()).toHaveCount(0);
  await expect(finder()).toBeFocused();
  expect(await firstRow()).toEqual(before);
});

test('the keyboard reaches it before the rows and goes on from the word', async () => {
  await finder().focus();
  await page.keyboard.press('Enter');
  await expect(grid().locator('[aria-current]')).toBeFocused();
  await expect(grid().locator('button[tabindex="0"]')).toHaveCount(1);
  await page.keyboard.press('Home');
  const [first, second, ...others] = await grid().getByRole('button').all();
  await expect(first).toBeFocused();
  await page.keyboard.press('ArrowRight');
  await expect(second).toBeFocused();
  await page.keyboard.press('ArrowLeft');
  await expect(first).toBeFocused();
  // down goes to the letter right below
  await page.keyboard.press('ArrowDown');
  const columns = await grid().getByRole('button').evaluateAll(buttons => {
    const [{offsetTop}] = buttons as HTMLElement[];
    return buttons.filter(button => (button as HTMLElement).offsetTop === offsetTop).length;
  });
  await expect(grid().getByRole('button').nth(columns)).toBeFocused();
  await page.keyboard.press('ArrowUp');
  await expect(first).toBeFocused();
  await page.keyboard.press('End');
  await expect(others.at(-1)!).toBeFocused();
  await page.keyboard.press('m');
  await expect(letter('M')).toBeFocused();
  await page.keyboard.press('Enter');
  await expect(grid()).toHaveCount(0);
  await expectAtFirstWordOf('M');
  const headword = (await firstRow()).headword;
  await expect(page.locator('[role="row"]:focus h2')).toContainText(headword);
  await page.keyboard.press('ArrowDown');
  await expect(page.locator('[role="row"]:focus h2')).not.toHaveText(headword);
});

async function reportScrollsAfter(delay: number): Promise<void> {
  await page.evaluate(delay => {
    window.addEventListener('scroll', event => {
      const target = event.target;
      if (!event.isTrusted || !(target instanceof Element)) return;
      event.stopImmediatePropagation();
      setTimeout(() => target.dispatchEvent(new Event('scroll')), delay);
    }, {capture: true});
  }, delay);
}

// 400 ms as WebKit can, and 2.5 s as a slow device can, or a row that takes that long to load
for (const delay of [400, 2500]) {
  test(`the keyboard goes on from the word also when the browser reports the scroll ${delay} ms late`, async () => {
    // The entry is loaded by then, so its row is there at once, but hidden until the list has measured it.
    await reportScrollsAfter(delay);
    await openGrid();
    await letter('M').focus();
    await page.keyboard.press('Enter');
    await expectAtFirstWordOf('M');
    await expect(page.locator('[role="row"]:focus h2')).toContainText((await firstRow()).headword);
  });
}

test('goes with the headword sort and covers only the words listed', async () => {
  await projectPage.entriesList.searchInput.fill('a');
  await projectPage.entriesList.waitForResults();
  // a search sorts by best match, where words of one letter are not together
  await expect(finder()).toHaveCount(0);

  await page.getByRole('button', {name: /Best match/}).click();
  await page.getByRole('menuitem', {name: 'Headword Z-A'}).click();
  await expect(finder()).toBeVisible();
  await openGrid();
  const names = await grid().getByRole('button').evaluateAll(buttons => buttons.map(button => button.getAttribute('aria-label')!));
  expect(names.at(-1)).toBe('Other characters');
  expect(names.slice(0, -1)).toEqual(names.slice(0, -1).sort().reverse());
  await letter('N').click();
  await expect(grid()).toHaveCount(0);
  await projectPage.entriesList.waitForSkeletonsToResolve();
  await expect.poll(async () => (await firstRow()).headword).toMatch(/^n/i);

  await projectPage.entriesList.searchInput.fill('nyumba');
  await projectPage.entriesList.waitForResults();
  // so few words that they fit on a screen or two
  await expect(finder()).toHaveCount(0);
});

test('covers only the letters a filter leaves, at their new places', async () => {
  await openGrid();
  const all = await grid().getByRole('button').count();
  await page.keyboard.press('Escape');
  await page.evaluate(async () => {
    const api = window.__PLAYWRIGHT_UTILS__.demoApi as unknown as {getFilteredEntries: (...args: unknown[]) => IEntry[]};
    const filtered = api.getFilteredEntries.bind(api);
    const initial = (e: IEntry) => (e.citationForm.seh || e.lexemeForm.seh || '')[0]?.toLowerCase();
    api.getFilteredEntries = (...args) => filtered(...args).filter(e => 'cnt'.includes(initial(e) ?? '-'));
    await window.__PLAYWRIGHT_UTILS__.demoApi.updateEntry({} as IEntry, (window.__PLAYWRIGHT_UTILS__.demoApi as unknown as {_entries: IEntry[]})._entries[0]);
  });
  await expect(async () => {
    await openGrid();
    const count = await grid().getByRole('button').count();
    if (count !== 3) await page.keyboard.press('Escape');
    expect(count).toBe(3);
  }).toPass();
  expect(all).toBeGreaterThan(3);
  await letter('T').click();
  await projectPage.entriesList.waitForSkeletonsToResolve();
  await expect.poll(async () => (await firstRow()).headword).toMatch(/^t/i);
});

test('moves along when words are added', async () => {
  await goTo('N');
  await expectAtFirstWordOf('N');
  await page.evaluate(async () => {
    const api = window.__PLAYWRIGHT_UTILS__.demoApi;
    const [first] = await api.getEntries({offset: 0, count: 1, order: {field: 'Headword' as never, writingSystem: 'default', ascending: true}});
    for (let i = 0; i < 20; i++) {
      await api.createEntry({...first, id: crypto.randomUUID(), citationForm: {}, lexemeForm: {seh: `baaa${i}`}, senses: []}, {} as never);
    }
  });
  await page.waitForTimeout(1500);
  await goTo('T');
  await expectAtFirstWordOf('T');
});

test('a jump while words are being added still ends at its letter', async () => {
  await page.evaluate(async () => {
    const api = window.__PLAYWRIGHT_UTILS__.demoApi;
    const getEntryLetters = api.getEntryLetters.bind(api);
    let release = () => {};
    const released = new Promise<void>(resolve => release = resolve);
    Object.assign(window, {asked: false, release});
    api.getEntryLetters = async (...args) => {
      const letters = await getEntryLetters(...args);
      Object.assign(window, {asked: true});
      await released;
      return letters;
    };
    const [first] = await api.getEntries({offset: 0, count: 1, order: {field: 'Headword' as never, writingSystem: 'default', ascending: true}});
    for (let i = 0; i < 20; i++) {
      await api.createEntry({...first, id: crypto.randomUUID(), citationForm: {}, lexemeForm: {seh: `baaa${i}`}, senses: []}, {} as never);
    }
  });
  // the rows are the new ones, the letters still the old ones
  await page.waitForTimeout(1500);
  await openGrid();
  await page.waitForFunction(() => (window as unknown as {asked: boolean}).asked);
  await letter('N').click();
  await expect(grid()).toHaveCount(0);
  await projectPage.entriesList.waitForSkeletonsToResolve();
  expect((await firstRow()).headword).not.toMatch(/^n/i);

  await page.evaluate(() => (window as unknown as {release: () => void}).release());
  await expectAtFirstWordOf('N');
});

test('an edit loads no letters, moving the list or opening the grid does, and the grid has a new letter at once', async () => {
  await page.evaluate(() => {
    const api = window.__PLAYWRIGHT_UTILS__.demoApi;
    const getEntryLetters = api.getEntryLetters.bind(api);
    Object.assign(window, {lettersLoaded: 0});
    api.getEntryLetters = (...args) => {
      (window as unknown as {lettersLoaded: number}).lettersLoaded++;
      return getEntryLetters(...args);
    };
  });
  const loaded = () => page.evaluate(() => (window as unknown as {lettersLoaded: number}).lettersLoaded);
  const addWord = (headword: string) => page.evaluate(async headword => {
    const api = window.__PLAYWRIGHT_UTILS__.demoApi;
    const [first] = await api.getEntries({offset: 0, count: 1, order: {field: 'Headword' as never, writingSystem: 'default', ascending: true}});
    await api.createEntry({...first, id: crypto.randomUUID(), citationForm: {}, lexemeForm: {seh: headword}, senses: []}, {} as never);
  }, headword);
  const showsWord = (headword: string) =>
    expect(projectPage.entriesList.entryRows.filter({hasText: headword}).first()).toBeVisible();

  await addWord('aaaa');
  await showsWord('aaaa');
  await addWord('xaxa');
  await page.waitForTimeout(1000);
  expect(await loaded()).toBe(0);

  await openGrid();
  await expect(letter('X')).toBeVisible();
  await expect(grid().locator('[aria-current]')).toBeFocused();
  expect(await loaded()).toBe(1);
  await letter('X').click();
  await expectAtFirstWordOf('X');
  expect(await loaded()).toBe(1);

  await addWord('aaab');
  await page.waitForTimeout(1000);
  await projectPage.entriesList.scrollToPixels(0);
  await showsWord('aaab');
  await expect.poll(loaded).toBe(2);
});

test('goes when its letters fail to load, and the list stays', async () => {
  await page.evaluate(async () => {
    const api = window.__PLAYWRIGHT_UTILS__.demoApi as unknown as {
      getEntryLetters: () => Promise<never>, _entries: IEntry[], updateEntry: (a: IEntry, b: IEntry) => Promise<IEntry>,
    };
    api.getEntryLetters = () => Promise.reject(new Error('no letters'));
    await api.updateEntry({} as IEntry, api._entries[0]);
  });
  await page.waitForTimeout(1000);
  await projectPage.entriesList.scrollToPercent(0.5);
  await expect(finder()).toHaveCount(0);
  await expect(projectPage.entriesList.entryRows.first()).toBeVisible();
  await expect(page.getByText('no letters')).toHaveCount(0);
});

/** Replaces the demo's words by `perLetter` ones for each of the letters, sorted in that order. */
async function useAlphabet(letters: string[], perLetter: number): Promise<void> {
  await page.evaluate(async ({letters, perLetter}) => {
    type Word = IEntry & {initial: number};
    const api = window.__PLAYWRIGHT_UTILS__.demoApi as unknown as {
      _entries: Word[], getFilteredSortedEntries: (query?: string, options?: IIndexQueryOptions) => Word[],
      getEntryLetters: (query?: string, options?: IIndexQueryOptions) => Promise<{letter: string, index: number}[]>,
      updateEntry: (before: IEntry, after: IEntry) => Promise<IEntry>,
    };
    const [template] = api._entries;
    api._entries = letters.flatMap((letter, initial) => Array.from({length: perLetter}, (_, i) => ({
      ...template, id: crypto.randomUUID(), initial, homographNumber: 0, citationForm: {}, lexemeForm: {seh: `${letter}${i}`},
    })));
    api.getFilteredSortedEntries = (_, options) => options?.order.ascending === false ? [...api._entries].reverse() : [...api._entries];
    Object.assign(window, {askedForAlphabet: false});
    api.getEntryLetters = (query, options) => Promise.resolve(Object.assign(window, {askedForAlphabet: true}) && api.getFilteredSortedEntries(query, options)
      .flatMap(({initial}, index, words) => words[index - 1]?.initial === initial ? [] : [{letter: letters[initial], index}]));
    await api.updateEntry(api._entries[0], api._entries[0]);
  }, {letters, perLetter});
  await expect.poll(async () => (await firstRow()).headword).toBe(`${letters[0]}0`);
  // moving the list loads the letters that changed meanwhile
  await projectPage.entriesList.scrollToPixels(300);
  await projectPage.entriesList.waitForSkeletonsToResolve();
  await page.waitForFunction(() => (window as unknown as {askedForAlphabet: boolean}).askedForAlphabet);
  await projectPage.entriesList.scrollToPixels(0);
  await expect.poll(async () => (await firstRow()).headword).toBe(`${letters[0]}0`);
}

const characters = (first: string, count: number) =>
  Array.from({length: count}, (_, i) => String.fromCodePoint(first.codePointAt(0)! + i));

test('a letter whose words go while the grid is open leads to the next one, and nothing moves in the grid', async () => {
  await useAlphabet([...'abcdefgh'], 10);
  await expect(finder()).toHaveAccessibleName('Go to letter, now at A');
  await openGrid();
  await page.evaluate(async () => {
    const api = window.__PLAYWRIGHT_UTILS__.demoApi as unknown as {_entries: IEntry[], updateEntry: (a: IEntry, b: IEntry) => Promise<IEntry>};
    api._entries = api._entries.filter(({lexemeForm}) => !/^[bcd]/.test(lexemeForm.seh));
    await api.updateEntry(api._entries[0], api._entries[0]);
  });
  await page.waitForTimeout(1500);
  await expect(grid().getByRole('button')).toHaveText([...'ABCDEFGH']);
  await letter('C').click();
  await projectPage.entriesList.waitForSkeletonsToResolve();
  await expect.poll(async () => (await firstRow()).headword).toBe('e0');
  await expect(finder()).toHaveAccessibleName('Go to letter, now at E');
});

test('an Arabic alphabet runs from right to left, also for the arrow keys', async () => {
  await useAlphabet([...'ابتثجحخد'], 10);
  await openGrid();
  const [first, second] = await grid().getByRole('button').all();
  expect((await second.boundingBox())!.x).toBeLessThan((await first.boundingBox())!.x);
  await expect(first).toBeFocused();
  await page.keyboard.press('ArrowLeft');
  await expect(second).toBeFocused();
  await page.keyboard.press('Enter');
  await projectPage.entriesList.waitForSkeletonsToResolve();
  await expect.poll(async () => (await firstRow()).headword).toBe('ب0');
});

test('of 1,500 characters the grid has evenly spaced ones, and each is right', async () => {
  const all = characters('一', 1500);
  await useAlphabet(all, 2);
  await openGrid();
  const shown = await grid().getByRole('button').allInnerTexts();
  expect(shown.length).toBeGreaterThan(40);
  expect(shown.length).toBeLessThanOrEqual(60);
  await grid().getByRole('button').nth(30).click();
  await projectPage.entriesList.waitForSkeletonsToResolve();
  await expect.poll(async () => (await firstRow()).headword).toBe(`${shown[30]}0`);
  // the button names the very character the list is at, the grid the one before it
  await projectPage.entriesList.scrollToPixels(await projectPage.entriesList.vlist.evaluate(list => list.scrollTop + 1000));
  await expect(finder()).not.toHaveAccessibleName(`Go to letter, now at ${shown[30]}`);
  const now = (await finder().innerText()).trim();
  expect(shown).not.toContain(now);
  await openGrid();
  await expect(grid().locator('[aria-current]')).toHaveText(shown[30]);
});

test.describe('on a phone', () => {
  test.use({viewport: PHONE, hasTouch: true});

  test('48 letters in the size of a fingertip, all in reach', async () => {
    const letters = characters('ก', 46);
    await useAlphabet([...letters, 'ngb', "ng'"], 5);
    await finder().tap();
    await expect(grid()).toBeVisible();
    // six beside each other even on the narrowest phones
    await page.setViewportSize({...PHONE, width: 360});
    const tops = await grid().getByRole('button').evaluateAll(buttons => buttons.map(button => (button as HTMLElement).offsetTop));
    expect(tops.filter(top => top === tops[0])).toHaveLength(6);
    for (const button of await grid().getByRole('button').all()) {
      await button.scrollIntoViewIfNeeded();
      const box = (await button.boundingBox())!;
      expect(box.width).toBeGreaterThanOrEqual(48);
      expect(box.height).toBeGreaterThanOrEqual(48);
      expect(await button.evaluate(elem => elem.scrollWidth <= elem.clientWidth)).toBe(true);
    }
    await letter("Ng'").tap();
    await expect(grid()).toHaveCount(0);
    await projectPage.entriesList.waitForSkeletonsToResolve();
    await expect(projectPage.entriesList.entryRows.filter({hasText: "ng'0"})).toBeInViewport();
    // the buttons don't cover the last word
    await projectPage.entriesList.scrollToPercent(1);
    const lastRow = (await projectPage.entriesList.entryRows.filter({hasText: "ng'4"}).boundingBox())!;
    const button = (await finder().boundingBox())!;
    expect(button.height).toBeGreaterThanOrEqual(48);
    expect(lastRow.y + lastRow.height).toBeLessThanOrEqual(button.y);
  });

  test('Back closes the grid and stays in the list', async () => {
    await finder().tap();
    await expect(grid()).toBeVisible();
    await page.goBack();
    await expect(grid()).toHaveCount(0);
    await expect(projectPage.entriesList.entryRows.first()).toBeVisible();
  });
});
