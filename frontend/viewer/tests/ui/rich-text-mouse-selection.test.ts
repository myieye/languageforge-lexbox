import {expect, test, type Locator, type Page} from '@playwright/test';
import type {IRichMultiString} from '$lib/dotnet-types';
import {DemoProjectPage} from './demo-project.page';

const oneSpan = [{text: 'old text', ws: 'en'}];
const twoSpans = [
  {text: 'old ', ws: 'en'},
  {text: 'text', ws: 'de'},
];
/** Longer than ProseMirror waits for the next click of a double click. A person can set the system to wait longer. */
const slow = 600;

test.describe('Selecting text in a rich-text field with the mouse', () => {
  async function openNote(page: Page, spans: {text: string; ws: string}[]): Promise<Locator> {
    const projectPage = new DemoProjectPage(page);
    await projectPage.goto();
    const entryId = await projectPage.api.getEntryIdAtIndex(1);
    await page.evaluate(
      async ({entryId, spans}) => {
        const api = window.__PLAYWRIGHT_UTILS__.demoApi;
        const before = (await api.getEntry(entryId))!;
        await api.updateEntry(before, {...before, note: {en: {spans}}});
      },
      {entryId, spans},
    );
    await projectPage.entriesList.selectEntryByIndex(1);
    await projectPage.entryView.waitForEntryLoaded();
    const note = page.locator('[data-field-id="note"] [contenteditable="true"]').first();
    await expect(note).toHaveText('old text');
    return note;
  }

  async function clickText(page: Page, note: Locator, count: number, pause = 0): Promise<void> {
    await note.scrollIntoViewIfNeeded();
    const {x, y, height} = (await note.locator('span').first().boundingBox())!;
    await page.mouse.move(x + 8, y + height / 2);
    for (let clickCount = 1; clickCount <= count; clickCount++) {
      if (clickCount > 1) await page.waitForTimeout(pause);
      await page.mouse.down({clickCount});
      await page.mouse.up({clickCount});
    }
  }

  for (const [name, spans, count, pause] of [
    ['three clicks', oneSpan, 3, 0],
    ['three slow clicks', oneSpan, 3, slow],
    ['four clicks', oneSpan, 4, 0],
    ['three clicks on text in two writing systems', twoSpans, 3, 0],
  ] as const) {
    test(`${name} select the whole text`, async ({page}) => {
      const note = await openNote(page, [...spans]);
      await clickText(page, note, count, pause);
      await page.keyboard.type('new');
      await expect(note).toHaveText('new');
      await page.keyboard.press('ControlOrMeta+z');
      await expect(note).toHaveText('old text');
    });
  }

  for (const count of [3, 4]) {
    test(`${count} clicks select the whole text of a read-only field`, async ({page}) => {
      await openNote(page, twoSpans);
      await page.evaluate(() => window.__PLAYWRIGHT_UTILS__.setWrite(false));
      const note = page.locator('[data-field-id="note"] [role="textbox"][contenteditable="false"]').first();
      await expect(note).toHaveText('old text');
      await clickText(page, note, 2); // replacing a selected word took more
      await page.waitForTimeout(slow);
      await clickText(page, note, count);
      await page.waitForTimeout(100); // for a late change of the selection
      // the browser adds the end of the line
      expect(await page.evaluate(() => getSelection()!.toString())).toMatch(/^old text\n?$/);
    });
  }

  for (const pause of [0, slow]) {
    test(`two clicks ${pause} ms apart select a word`, async ({page}) => {
      const note = await openNote(page, oneSpan);
      await clickText(page, note, 2, pause);
      await page.keyboard.type('new');
      await expect(note).toHaveText('new text');
    });
  }
});
