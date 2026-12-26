import {expect, test, type Page} from '@playwright/test';

import type {IEntry} from '$lib/dotnet-types';
import {DemoProjectPage} from './demo-project.page';

const PHONE = {width: 375, height: 740};

let projectPage: DemoProjectPage;
let page: Page;

const bar = () => page.getByRole('toolbar', {name: 'Jump to letter'});
const letter = (name: string) => bar().getByRole('button', {name, exact: true});

test.beforeEach(async ({page: testPage}) => {
  page = testPage;
  projectPage = new DemoProjectPage(page);
  await projectPage.goto();
  await expect(bar().getByRole('button').first()).toBeVisible();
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
  await expect(letter(name)).toHaveAttribute('aria-current', 'location');
}

async function dragTo(from: string, to: string): Promise<void> {
  const start = (await letter(from).boundingBox())!;
  const end = (await letter(to).boundingBox())!;
  await page.mouse.move(start.x + start.width / 2, start.y + start.height / 2);
  await page.mouse.down();
  await page.mouse.move(end.x + end.width / 2, end.y + end.height / 2, {steps: 20});
}

test('jumps to the first word of a letter, keeps every word and leaves the selection alone', async () => {
  await projectPage.entriesList.entryRows.nth(2).click();
  const selected = await page.evaluate(() => new URLSearchParams(location.search).get('entryId'));
  const first = await firstRow();

  for (const name of ['N', 'C', 'T']) {
    await letter(name).click();
    await expectAtFirstWordOf(name);
  }

  expect(await page.evaluate(() => new URLSearchParams(location.search).get('entryId'))).toBe(selected);
  await projectPage.entriesList.showSelectedButton.click();
  await expect(projectPage.entriesList.selectedEntry).toBeVisible();
  await projectPage.entriesList.scrollToPixels(0);
  await expect.poll(async () => (await firstRow()).headword).toBe(first.headword);
});

test('follows the list as it scrolls', async () => {
  await expect(bar().locator('[aria-current]')).toHaveCount(1);
  const first = await bar().locator('[aria-current]').getAttribute('aria-label');
  await projectPage.entriesList.scrollToPercent(0.5);
  await projectPage.entriesList.waitForSkeletonsToResolve();
  const {headword} = await firstRow();
  const current = await bar().locator('[aria-current]').getAttribute('aria-label');
  expect(current).not.toBe(first);
  expect(headword.localeCompare(current!, 'seh', {sensitivity: 'base'})).toBeGreaterThanOrEqual(0);

  // also after a jump, which first highlights the letter picked
  await letter('N').click();
  await expectAtFirstWordOf('N');
  await projectPage.entriesList.scrollToPixels(0);
  await expect(bar().locator('[aria-current]')).toHaveAttribute('aria-label', first!);
});

test('dragging shows the letter and loads only where it ends', async () => {
  await page.evaluate(() => {
    const api = window.__PLAYWRIGHT_UTILS__.demoApi;
    const getEntries = api.getEntries.bind(api);
    const offsets: number[] = [];
    Object.assign(window, {offsets});
    api.getEntries = options => {
      offsets.push(options!.offset);
      return getEntries(options);
    };
  });
  await dragTo('B', 'S');
  await expect(page.getByTestId('letter-bubble')).toHaveText('S');
  await page.mouse.up();
  await expect(page.getByTestId('letter-bubble')).toHaveCount(0);
  await expectAtFirstWordOf('S');
  expect((await page.evaluate(() => (window as unknown as {offsets: number[]}).offsets)).length).toBeLessThanOrEqual(4);
});

test('the keyboard reaches it before the rows and goes on from the word', async () => {
  await bar().locator('[tabindex="0"]').focus();
  await page.keyboard.press('Home');
  await page.keyboard.press('ArrowDown');
  await page.keyboard.press('m');
  await expect(letter('M')).toBeFocused();
  await expect(bar().locator('button[tabindex="0"]')).toHaveCount(1);
  await page.keyboard.press('Enter');
  await expectAtFirstWordOf('M');
  const headword = (await firstRow()).headword;
  await expect(page.locator('[role="row"]:focus h2')).toContainText(headword);
  await page.keyboard.press('ArrowDown');
  await expect(page.locator('[role="row"]:focus h2')).not.toHaveText(headword);

  await bar().locator('[tabindex="0"]').focus();
  await page.keyboard.press('Tab');
  expect(await page.evaluate(() => !!document.activeElement?.closest('[role="table"]'))).toBe(true);
});

test('the keyboard goes on from the word also when the browser reports the scroll late', async () => {
  // As WebKit can. The entry is loaded by then, so its row is there at once, but hidden until the list has measured it.
  await page.evaluate(() => {
    window.addEventListener('scroll', event => {
      const target = event.target;
      if (!event.isTrusted || !(target instanceof Element)) return;
      event.stopImmediatePropagation();
      setTimeout(() => target.dispatchEvent(new Event('scroll')), 400);
    }, {capture: true});
  });
  await letter('M').focus();
  await page.keyboard.press('Enter');
  await expectAtFirstWordOf('M');
  await expect(page.locator('[role="row"]:focus h2')).toContainText((await firstRow()).headword);
});

test('goes with the headword sort and covers only the words listed', async () => {
  await projectPage.entriesList.searchInput.fill('a');
  await projectPage.entriesList.waitForResults();
  // a search sorts by best match, where words of one letter are not together
  await expect(bar()).toHaveCount(0);

  await page.getByRole('button', {name: /Best match/}).click();
  await page.getByRole('menuitem', {name: 'Headword Z-A'}).click();
  await expect(bar().getByRole('button').first()).toBeVisible();
  const names = await bar().getByRole('button').evaluateAll(buttons => buttons.map(button => button.getAttribute('aria-label')!));
  expect(names.at(-1)).toBe('Other characters');
  expect(names.slice(0, -1)).toEqual(names.slice(0, -1).sort().reverse());
  await letter('N').click();
  await projectPage.entriesList.waitForSkeletonsToResolve();
  await expect.poll(async () => (await firstRow()).headword).toMatch(/^n/i);

  await projectPage.entriesList.searchInput.fill('nyumba');
  await projectPage.entriesList.waitForResults();
  // so few words that they fit on a screen or two
  await expect(bar()).toHaveCount(0);
});

test('covers only the letters a filter leaves, at their new places', async () => {
  const all = await bar().getByRole('button').count();
  await page.evaluate(async () => {
    const api = window.__PLAYWRIGHT_UTILS__.demoApi as unknown as {getFilteredEntries: (...args: unknown[]) => IEntry[]};
    const filtered = api.getFilteredEntries.bind(api);
    const initial = (e: IEntry) => (e.citationForm.seh || e.lexemeForm.seh || '')[0]?.toLowerCase();
    api.getFilteredEntries = (...args) => filtered(...args).filter(e => 'cnt'.includes(initial(e) ?? '-'));
    await window.__PLAYWRIGHT_UTILS__.demoApi.updateEntry({} as IEntry, (window.__PLAYWRIGHT_UTILS__.demoApi as unknown as {_entries: IEntry[]})._entries[0]);
  });
  await expect(bar().getByRole('button')).toHaveCount(3);
  expect(all).toBeGreaterThan(3);
  await letter('T').click();
  await projectPage.entriesList.waitForSkeletonsToResolve();
  await expect.poll(async () => (await firstRow()).headword).toMatch(/^t/i);
});

test('moves along when words are added', async () => {
  await letter('N').click();
  await expectAtFirstWordOf('N');
  await page.evaluate(async () => {
    const api = window.__PLAYWRIGHT_UTILS__.demoApi;
    const [first] = await api.getEntries({offset: 0, count: 1, order: {field: 'Headword' as never, writingSystem: 'default', ascending: true}});
    for (let i = 0; i < 20; i++) {
      await api.createEntry({...first, id: crypto.randomUUID(), citationForm: {}, lexemeForm: {seh: `baaa${i}`}, senses: []}, {} as never);
    }
  });
  await page.waitForTimeout(1500);
  await letter('T').click();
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
  await page.waitForFunction(() => (window as unknown as {asked: boolean}).asked);
  // the rows are the new ones, the letters still the old ones
  await letter('N').click();
  await projectPage.entriesList.waitForSkeletonsToResolve();
  expect((await firstRow()).headword).not.toMatch(/^n/i);

  await page.evaluate(() => (window as unknown as {release: () => void}).release());
  await expectAtFirstWordOf('N');
});

test('goes when its letters fail to load, and the list stays', async () => {
  await page.evaluate(async () => {
    const api = window.__PLAYWRIGHT_UTILS__.demoApi as unknown as {
      getEntryLetters: () => Promise<never>, _entries: IEntry[], updateEntry: (a: IEntry, b: IEntry) => Promise<IEntry>,
    };
    api.getEntryLetters = () => Promise.reject(new Error('no letters'));
    await api.updateEntry({} as IEntry, api._entries[0]);
  });
  await expect(bar()).toHaveCount(0);
  await expect(projectPage.entriesList.entryRows.first()).toBeVisible();
  await expect(page.getByText('no letters')).toHaveCount(0);
});

test.describe('on a phone', () => {
  test.use({viewport: PHONE, hasTouch: true});

  test('a tap jumps, and the bar covers neither the rows nor the New button', async () => {
    await letter('N').tap();
    await expectAtFirstWordOf('N');
    const barBox = (await bar().boundingBox())!;
    const rowBox = (await projectPage.entriesList.entryRows.first().boundingBox())!;
    expect(rowBox.x + rowBox.width).toBeLessThanOrEqual(barBox.x + 1);
    expect(barBox.x + barBox.width).toBeLessThanOrEqual(PHONE.width);
    for (const button of await page.locator('.absolute.bottom-4 button').all()) {
      const box = (await button.boundingBox())!;
      expect(box.x + box.width).toBeLessThanOrEqual(barBox.x + 1);
    }
  });
});

test('leaves out labels, but no letter, when there is little height', async () => {
  await page.setViewportSize({width: 1000, height: 420});
  const count = await bar().getByRole('button').count();
  await expect.poll(() => bar().locator('bdi').count()).toBeLessThan(count);
  const barBox = (await bar().boundingBox())!;
  const last = (await bar().getByRole('button').last().boundingBox())!;
  expect(last.y + last.height).toBeLessThanOrEqual(barBox.y + barBox.height + 1);
  await letter('T').click();
  await expect(letter('T')).toHaveAttribute('aria-current', 'location');
});
