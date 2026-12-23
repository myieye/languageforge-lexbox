import {expect, test, type Page} from '@playwright/test';

import type {IEntry} from '$lib/dotnet-types';
import {RichTextToggle} from '$lib/dotnet-types/generated-types/MiniLcm/Models/RichTextToggle';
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

  test('is saved at once when the page closes, before Blazor stops sending', async ({page}) => {
    const projectPage = new DemoProjectPage(page);
    await projectPage.goto();
    const {entryId, headword} = await projectPage.api.getEntryAtIndex(10);
    await projectPage.selectEntryByFilter(headword);
    await (await projectPage.entryView.getLexemeInput()).fill('typed-in-a-frame');
    await page.evaluate(() => {
      window.dispatchEvent(new Event('fwlite-page-closing')); // from App.razor
      window.__PLAYWRIGHT_UTILS__.demoApi.updateEntry = () => Promise.reject(new Error('The circuit is no longer available'));
    });
    await expect.poll(() => projectPage.api.getEntryLexeme(entryId)).toBe('typed-in-a-frame');
  });

  test('is saved when it is changed back after the page was hidden', async ({page}) => {
    const projectPage = new DemoProjectPage(page);
    await projectPage.goto();
    const {entryId, headword} = await projectPage.api.getEntryAtIndex(10);
    await projectPage.selectEntryByFilter(headword);
    const original = await projectPage.api.getEntryLexeme(entryId);
    const input = await projectPage.entryView.getLexemeInput();
    await input.click();
    await page.keyboard.press('End');
    await page.keyboard.type('x');
    await leavePage(page, 'visibilitychange');
    await expect.poll(() => projectPage.api.getEntryLexeme(entryId)).toBe(`${original}x`);
    await page.waitForTimeout(300); // the refresh after the save
    await page.keyboard.press('Backspace');
    await page.keyboard.press('Tab');
    await expect.poll(() => projectPage.api.getEntryLexeme(entryId)).toBe(original);
  });

  test('takes over formatting that changed elsewhere, even with the same text', async ({page}) => {
    const projectPage = new DemoProjectPage(page);
    await projectPage.goto();
    const {entryId, headword} = await projectPage.api.getEntryWithEnglishGloss();
    await projectPage.selectEntryByFilter(headword);
    const setSpans = (bold?: RichTextToggle) => page.evaluate(async ([id, bold]) => {
      const api = window.__PLAYWRIGHT_UTILS__.demoApi;
      const entry = (await api.getEntry(id))!;
      const changed = structuredClone(entry);
      changed.senses[0].definition = {en: {spans: [{text: 'plain ', ws: 'en'}, {text: 'word', ws: 'en', bold}]}};
      await api.updateEntry(entry, changed);
    }, [entryId, bold] as const);
    await setSpans();
    const definition = page.locator('[data-field-id="definition"] [contenteditable="true"]').first();
    await expect(definition).toHaveText('plain word');
    await definition.click();
    await setSpans(RichTextToggle.On);
    await page.waitForTimeout(300);
    await page.keyboard.press('End');
    await page.keyboard.type('!');
    await page.keyboard.press('Tab');
    const savedDefinition = async () => JSON.stringify(((await projectPage.api.getEntry(entryId)) as IEntry).senses[0].definition);
    await expect.poll(savedDefinition).toContain('word!');
    expect(await savedDefinition()).toContain(`"bold":${RichTextToggle.On}`);
  });

  test('keeps the caret and the text as typed while it is saved', async ({page}) => {
    const projectPage = new DemoProjectPage(page);
    await projectPage.goto();
    const {entryId, headword} = await projectPage.api.getEntryWithEnglishGloss();
    // The real backend stores text decomposed
    await page.evaluate(() => {
      const api = window.__PLAYWRIGHT_UTILS__.demoApi;
      const updateEntry = api.updateEntry.bind(api);
      api.updateEntry = (before, after) => updateEntry(before, JSON.parse(JSON.stringify(after).normalize('NFD')) as typeof after);
    });
    await projectPage.selectEntryByFilter(headword);
    const gloss = await projectPage.entryView.getGlossInput(0, 'Eng');
    const definition = page.locator('[data-field-id="definition"] [contenteditable="true"]').first();
    for (const [field, word] of [[gloss, 'one'], [definition, 'two']] as const) {
      await field.click();
      await page.keyboard.press('ControlOrMeta+a');
      await page.keyboard.type(`\u00e9 \u00e9 ${word}`);
      for (let i = 0; i < 4; i++) await page.keyboard.press('ArrowLeft');
      await leavePage(page, 'visibilitychange');
      await expect.poll(async () => JSON.stringify(await projectPage.api.getEntry(entryId))).toContain(`e\u0301 e\u0301 ${word}`);
      await page.waitForTimeout(600); // the refresh after the save
      await page.keyboard.type('X');
      expect(await field.evaluate((e) => (e instanceof HTMLInputElement ? e.value : e.textContent))).toBe(`\u00e9 \u00e9X ${word}`);
    }
  });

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
