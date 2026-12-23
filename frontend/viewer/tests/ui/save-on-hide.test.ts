import {expect, test, type Page} from '@playwright/test';

import type {IEntry} from '$lib/dotnet-types';
import {DemoProjectPage} from './demo-project.page';

function setPageVisibility(page: Page, state: DocumentVisibilityState): Promise<void> {
  return page.evaluate((state) => {
    Object.defineProperty(document, 'visibilityState', {value: state, configurable: true});
    document.dispatchEvent(new Event('visibilitychange'));
  }, state);
}

/** Records every entry the page saves from here on, in order. */
async function recordSaves(page: Page): Promise<() => Promise<IEntry[]>> {
  await page.evaluate(() => {
    const api = window.__PLAYWRIGHT_UTILS__.demoApi;
    const w = window as unknown as {savedEntries: IEntry[]};
    w.savedEntries = [];
    const {updateEntry, createEntry} = api;
    api.updateEntry = (before, after) => {
      w.savedEntries.push(structuredClone(after));
      return updateEntry.call(api, before, after);
    };
    api.createEntry = (entry, options) => {
      w.savedEntries.push(structuredClone(entry));
      return createEntry.call(api, entry, options);
    };
  });
  return () => page.evaluate(() => (window as unknown as {savedEntries: IEntry[]}).savedEntries);
}

function lexemes(entries: IEntry[]): string[] {
  return entries.map((entry) => entry.lexemeForm.seh);
}

function definitions(entries: IEntry[]): string[] {
  return entries.map((entry) => entry.senses[0].definition.en?.spans.map((span) => span.text).join('') ?? '');
}

test.describe('Typed edits are saved when the page is hidden', () => {
  let projectPage: DemoProjectPage;
  let savedEntries: () => Promise<IEntry[]>;

  test.beforeEach(async ({page}) => {
    projectPage = new DemoProjectPage(page);
    await projectPage.goto();
    const {headword} = await projectPage.api.getEntryWithEnglishGloss();
    await projectPage.selectEntryByFilter(headword);
    savedEntries = await recordSaves(page);
  });

  test('a plain field saves once and keeps its cursor', async ({page}) => {
    const input = await projectPage.entryView.getLexemeInput();
    await input.fill('kaba');
    await input.press('ArrowLeft');
    await input.press('ArrowLeft');
    expect(await savedEntries()).toEqual([]);

    await setPageVisibility(page, 'hidden');
    await expect.poll(async () => lexemes(await savedEntries())).toEqual(['kaba']);

    await setPageVisibility(page, 'visible');
    await expect(input).toBeFocused();
    await page.keyboard.type('mm');
    await expect(input).toHaveValue('kammba');
    await input.press('Tab');
    await expect.poll(async () => lexemes(await savedEntries())).toEqual(['kaba', 'kammba']);
  });

  test('a rich-text field saves once and keeps its cursor', async ({page}) => {
    const editor = page.locator('[data-field-id="definition"] [contenteditable="true"]').first();
    await editor.click();
    await page.keyboard.press('ControlOrMeta+a');
    await page.keyboard.type('house');
    await page.keyboard.press('ArrowLeft');
    await page.keyboard.press('ArrowLeft');
    // the editor hears about the cursor from a selectionchange event, which comes a task later
    await page.evaluate(() => new Promise(requestAnimationFrame));
    expect(await savedEntries()).toEqual([]);

    await setPageVisibility(page, 'hidden');
    await expect.poll(async () => definitions(await savedEntries())).toEqual(['house']);

    await setPageVisibility(page, 'visible');
    await expect(editor).toBeFocused();
    await page.keyboard.type('XX');
    await expect(editor).toHaveText('houXXse');
    await page.keyboard.press('Tab');
    await expect.poll(async () => definitions(await savedEntries())).toEqual(['house', 'houXXse']);
  });

  test('text still being composed is saved without ending the composition', async ({page, browserName}) => {
    test.skip(browserName !== 'chromium', 'Only Chromium lets a test drive an input method');
    const cdp = await page.context().newCDPSession(page);
    const input = await projectPage.entryView.getLexemeInput();
    const editor = page.locator('[data-field-id="definition"] [contenteditable="true"]').first();

    const text = {lexeme: await input.inputValue(), definition: await editor.textContent()};

    for (const field of [input, editor]) {
      await field.click();
      await page.keyboard.press('End');
      await cdp.send('Input.imeSetComposition', {text: 'ka', selectionStart: 2, selectionEnd: 2});
      await setPageVisibility(page, 'hidden');
      await setPageVisibility(page, 'visible');
      await cdp.send('Input.imeSetComposition', {text: 'kab', selectionStart: 3, selectionEnd: 3});
      await cdp.send('Input.insertText', {text: 'kaba'});
      await page.keyboard.press('Tab');
    }

    await expect.poll(async () => (await savedEntries()).length).toBe(4);
    const saves = await savedEntries();
    expect(lexemes(saves.slice(0, 2))).toEqual([`${text.lexeme}ka`, `${text.lexeme}kaba`]);
    expect(definitions(saves.slice(2))).toEqual([`${text.definition}ka`, `${text.definition}kaba`]);
  });

  test('ticks in an open list are saved and the list stays open', async ({page}) => {
    await page.locator('[data-field-id="semanticDomains"]').first().getByRole('combobox').click();
    const option = page.getByRole('option', {checked: false}).first();
    const name = await option.getAttribute('aria-label');
    await option.click();
    expect(await savedEntries()).toEqual([]);

    await setPageVisibility(page, 'hidden');
    await expect.poll(async () => (await savedEntries()).length).toBe(1);
    await expect(page.getByRole('option', {name: name!, exact: true})).toHaveAttribute('aria-checked', 'true');
  });

  for (const button of ['New Word', 'Add Meaning']) {
    test(`the ${button} dialog saves nothing and keeps its text`, async ({page}) => {
      await page.getByRole('button', {name: button}).first().click();
      const dialog = page.getByRole('dialog');
      const gloss = dialog.locator('[data-field-id="gloss"] input').first();
      await gloss.fill('draft');

      await setPageVisibility(page, 'hidden');
      await setPageVisibility(page, 'visible');
      await expect(gloss).toHaveValue('draft');
      await dialog.getByRole('button', {name: 'Cancel'}).click();
      await expect(dialog).toBeHidden();
      expect(await savedEntries()).toEqual([]);
    });
  }
});
