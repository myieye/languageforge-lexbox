import {expect, test, type Page} from '@playwright/test';

import {DemoProjectPage} from './demo-project.page';

const LEAVING = ['visibilitychange', 'pagehide', 'beforeunload'] as const;

async function leavePage(page: Page, via: (typeof LEAVING)[number]): Promise<void> {
  await page.evaluate((via) => {
    if (via !== 'visibilitychange') return window.dispatchEvent(new Event(via));
    Object.defineProperty(document, 'visibilityState', {value: 'hidden', configurable: true});
    return document.dispatchEvent(new Event(via));
  }, via);
}

/** Counts saves in session storage, which outlives a reload; the demo's entries don't. */
async function recordSaves(page: Page) {
  await page.evaluate(() => {
    const api = window.__PLAYWRIGHT_UTILS__.demoApi;
    const updateEntry = api.updateEntry.bind(api);
    api.updateEntry = (before, after) => {
      const saves = JSON.parse(sessionStorage.getItem('test-saves') ?? '[]') as unknown[];
      sessionStorage.setItem('test-saves', JSON.stringify([...saves, after]));
      return updateEntry(before, after);
    };
  });
  return () => page.evaluate(() => JSON.parse(sessionStorage.getItem('test-saves') ?? '[]') as {lexemeForm: {seh: string}}[]);
}

test.describe('Text typed in a field that still has focus', () => {
  for (const via of LEAVING) {
    test(`is saved once on ${via}`, async ({page}) => {
      const projectPage = new DemoProjectPage(page);
      await projectPage.goto();
      const {headword} = await projectPage.api.getEntryAtIndex(10);
      await projectPage.selectEntryByFilter(headword);
      const saves = await recordSaves(page);

      const input = await projectPage.entryView.getLexemeInput();
      await input.fill(`${headword}-1`);
      expect(await saves()).toHaveLength(0);

      await leavePage(page, via);
      await expect.poll(async () => (await saves()).map((e) => e.lexemeForm.seh)).toEqual([`${headword}-1`]);
      await expect(input).toBeFocused();

      await leavePage(page, via);
      await input.fill(`${headword}-2`);
      await leavePage(page, via);
      await input.blur();
      await expect.poll(async () => (await saves()).map((e) => e.lexemeForm.seh))
        .toEqual([`${headword}-1`, `${headword}-2`]);
    });
  }

  test('is saved by a real reload', async ({page}) => {
    const projectPage = new DemoProjectPage(page);
    await projectPage.goto();
    const {headword} = await projectPage.api.getEntryAtIndex(10);
    await projectPage.selectEntryByFilter(headword);
    const saves = await recordSaves(page);
    const input = await projectPage.entryView.getLexemeInput();
    await input.fill(`${headword}-reloaded`);

    await page.reload();

    expect((await saves()).map((e) => e.lexemeForm.seh)).toEqual([`${headword}-reloaded`]);
  });

  test('is saved in a rich-text field', async ({page}) => {
    const projectPage = new DemoProjectPage(page);
    await projectPage.goto();
    const {entryId, headword} = await projectPage.api.getEntryWithEnglishGloss();
    await projectPage.selectEntryByFilter(headword);
    const editor = page.locator('[data-field-id="definition"] [contenteditable="true"]').first();
    await editor.click();
    await page.keyboard.type('typed-while-hiding');
    await expect(editor).toContainText('typed-while-hiding');
    expect(JSON.stringify(await projectPage.api.getEntry(entryId))).not.toContain('typed-while-hiding');

    await leavePage(page, 'visibilitychange');

    await expect.poll(async () => JSON.stringify(await projectPage.api.getEntry(entryId))).toContain('typed-while-hiding');
  });
});
