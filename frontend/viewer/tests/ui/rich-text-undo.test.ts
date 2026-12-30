import {expect, test, type Locator, type Page} from '@playwright/test';
import type {IRichMultiString} from '$lib/dotnet-types';
import {DemoProjectPage} from './demo-project.page';

test.describe('Undo in a rich-text field', () => {
  let projectPage: DemoProjectPage;
  let entryId: string;
  let note: Locator;

  test.beforeEach(async ({page}) => {
    projectPage = new DemoProjectPage(page);
    await projectPage.goto();
    entryId = await projectPage.api.getEntryIdAtIndex(1);
    await setNote(page, entryId, 'old text');
    await projectPage.entriesList.selectEntryByIndex(1);
    await projectPage.entryView.waitForEntryLoaded();
    note = page.locator('[data-field-id="note"] [contenteditable="true"]').first();
    await expect(note).toHaveText('old text');
    await note.click();
  });

  type Span = {text: string; ws: string; bold?: string};

  async function setNote(page: Page, id: string, text: string | Span, ws = 'en'): Promise<void> {
    const span = typeof text === 'string' ? {text, ws} : text;
    await page.evaluate(
      async ({id, span}) => {
        const api = window.__PLAYWRIGHT_UTILS__.demoApi;
        const before = (await api.getEntry(id))!;
        await api.updateEntry(before, {...before, note: {en: {spans: [span]}} as IRichMultiString});
      },
      {id, span},
    );
  }

  async function setLiteralMeaning(page: Page, id: string, text: string): Promise<void> {
    await page.evaluate(
      async ({id, text}) => {
        const api = window.__PLAYWRIGHT_UTILS__.demoApi;
        const before = (await api.getEntry(id))!;
        await api.updateEntry(before, {...before, literalMeaning: {en: {spans: [{text, ws: 'en'}]}}});
      },
      {id, text},
    );
  }

  function literalMeaning(page: Page): Locator {
    return page.locator('[data-field-id="literalMeaning"] [contenteditable="true"]').first();
  }

  async function expectSaved(page: Page, text: string | Span, ws = 'en'): Promise<void> {
    await note.blur();
    await expect
      .poll(() =>
        page.evaluate(
          async (id) => (await window.__PLAYWRIGHT_UTILS__.demoApi.getEntry(id))!.note.en?.spans,
          entryId,
        ),
      )
      .toEqual([typeof text === 'string' ? {text, ws} : text]);
    // the entry is read again after a save
    await projectPage.entryView.waitForEntrySaved();
  }

  /** Also goes beyond the first step, which must change nothing. */
  async function press(page: Page, key: string): Promise<void> {
    for (let i = 0; i < 12; i++) await page.keyboard.press(key);
  }
  function undo(page: Page): Promise<void> {
    return press(page, 'ControlOrMeta+z');
  }

  // Shift+z is what Caps Lock makes of Shift+Z
  for (const redoKey of ['ControlOrMeta+y', 'ControlOrMeta+Shift+Z', 'ControlOrMeta+Shift+z']) {
    test(`typing over the whole text, then redo with ${redoKey}`, async ({page}) => {
      await page.keyboard.press('ControlOrMeta+a');
      await page.keyboard.type('new');
      await expect(note).toHaveText('new');

      await undo(page);
      await expect(note).toHaveText('old text');
      await press(page, redoKey);
      await expect(note).toHaveText('new');
      await expectSaved(page, 'new');
    });
  }

  test('typing over the whole text, after it was saved', async ({page}) => {
    await page.keyboard.press('ControlOrMeta+a');
    await page.keyboard.type('new');
    await expectSaved(page, 'new');

    await note.click();
    await undo(page);
    await expect(note).toHaveText('old text');
    await expectSaved(page, 'old text');
  });

  test('a save that decomposes the text', async ({page}) => {
    await page.keyboard.press('ControlOrMeta+a');
    await page.keyboard.type('n\u00e9');
    await expectSaved(page, 'n\u00e9');
    await setNote(page, entryId, 'ne\u0301');
    await projectPage.entryView.waitForEntrySaved();

    await note.click();
    await undo(page);
    await expect(note).toHaveText('old text');
  });

  test('deleting letter by letter, then typing', async ({page}) => {
    await page.keyboard.press('End');
    for (let i = 0; i < 'old text'.length; i++) await page.keyboard.press('Backspace');
    await expect(note).toHaveText('');
    await page.keyboard.type('new');
    await expect(note).toHaveText('new');

    await undo(page);
    await expect(note).toHaveText('old text');
  });

  test('deleting text of another writing system letter by letter, then typing', async ({page}) => {
    await setNote(page, entryId, 'alt', 'de');
    await expect(note).toHaveText('alt');
    await note.click();
    await page.keyboard.press('End');
    for (let i = 0; i < 'alt'.length; i++) await page.keyboard.press('Backspace');
    await page.keyboard.type('new');
    await expectSaved(page, 'new');

    await note.click();
    await undo(page);
    await expectSaved(page, 'alt', 'de');
  });

  test('removing text typed on a new line', async ({page}) => {
    await page.keyboard.press('End');
    for (const key of ['Shift+Enter', 'x', 'Backspace', 'Delete']) await page.keyboard.press(key);
    await page.keyboard.type('new');
    // also shows that the caret stayed on the new line
    await expect.poll(() => note.textContent()).toBe('old text\nnew');

    await undo(page);
    await expect.poll(() => note.textContent()).toBe('old text');
  });

  test('a change to another field keeps the undo steps', async ({page}) => {
    await page.keyboard.press('ControlOrMeta+a');
    await page.keyboard.type('new');
    await setLiteralMeaning(page, entryId, 'theirs');
    await expect(literalMeaning(page)).toHaveText('theirs');
    await expect(note).toHaveText('new');

    await undo(page);
    await expect(note).toHaveText('old text');
  });

  test("undo doesn't take away someone else's later text", async ({page}) => {
    await page.keyboard.press('ControlOrMeta+a');
    await page.keyboard.type('new');
    await expectSaved(page, 'new');
    await setNote(page, entryId, 'theirs');
    await expect(note).toHaveText('theirs');

    await note.click();
    await undo(page);
    await expect(note).toHaveText('theirs');
  });

  test("someone else's change of only the writing system or style is shown and kept", async ({page}) => {
    await page.keyboard.press('ControlOrMeta+a');
    await page.keyboard.type('new');
    await expectSaved(page, 'new');

    for (const span of [
      {text: 'new', ws: 'de'},
      {text: 'new', ws: 'en', bold: 'On'},
    ]) {
      await setNote(page, entryId, span);
      await expect(note.locator('.customized')).toHaveAttribute('title', `Writing system: ${span.ws}`);
      await note.click();
      await undo(page);
      await page.keyboard.press('End');
      await page.keyboard.type('er');
      await expectSaved(page, {...span, text: 'newer'});
      await setNote(page, entryId, 'new');
      await expect(note).toHaveText('new');
    }
  });

  test("undo doesn't bring in the text of another word", async ({page}) => {
    const otherId = await projectPage.api.getEntryIdAtIndex(2);
    await setNote(page, otherId, 'same');
    await setLiteralMeaning(page, entryId, 'first word');
    await setLiteralMeaning(page, otherId, 'other word');
    await page.keyboard.press('ControlOrMeta+a');
    await page.keyboard.type('same');
    await expectSaved(page, 'same');

    for (const [index, word] of [
      [2, 'other word'],
      [1, 'first word'],
    ] as const) {
      await projectPage.entriesList.selectEntryByIndex(index);
      await expect(literalMeaning(page)).toHaveText(word);
      await note.click();
      await undo(page);
      await expect(note).toHaveText('same');
    }
  });
});
