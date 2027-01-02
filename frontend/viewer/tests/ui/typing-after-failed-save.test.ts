import {expect, test} from '@playwright/test';
import {DemoProjectPage} from './demo-project.page';

/** A save fails while the same field is typed in again. What is saved then is what is on the screen, not a mix with the old text. */
test.describe('typing after a save that failed', () => {
  const typed = 'typed plural';
  // Where in the typing the answer comes: before the field is entered, when its text is selected, or after so many keys
  for (const failsAt of ['left', 'entered', 'selected', 1, 6, typed.length] as const) {
    test(`the answer comes at ${failsAt}`, async ({page}) => {
      const projectPage = new DemoProjectPage(page);
      await projectPage.goto();
      const entryId = await projectPage.api.getEntryIdAtIndex(1);
      await page.evaluate(async ([id, text]) => {
        const api = window.__PLAYWRIGHT_UTILS__.demoApi;
        const before = (await api.getEntry(id))!;
        await api.updateEntry(before, {...before, note: {en: {spans: [{text, ws: 'en'}]}}});
      }, [entryId, typed]);
      await projectPage.entriesList.selectEntryByIndex(1);
      await projectPage.entryView.waitForEntryLoaded();
      const field = page.locator('[data-field-id="note"]').getByRole('textbox').first();
      await expect(field).toHaveText(typed);
      await page.evaluate(() => {
        const api = window.__PLAYWRIGHT_UTILS__.demoApi;
        const save = api.updateEntryOverNewer.bind(api);
        api.updateEntryOverNewer = () => {
          api.updateEntryOverNewer = save;
          return new Promise((_, reject) => Object.assign(window, {failSave: () => reject(new Error('Cannot end task that has not been started'))}));
        };
      });
      const fail = async () => {
        await page.evaluate(() => (window as unknown as {failSave: () => void}).failSave());
        await expect(page.getByText('were not saved')).toBeVisible();
        await page.waitForTimeout(300); // the word is loaded again
      };

      await field.click();
      await page.keyboard.press('ControlOrMeta+a');
      await page.keyboard.press('Backspace');
      await page.keyboard.press('Tab');
      await expect(field).toHaveText('');
      await page.waitForFunction(() => 'failSave' in window);
      if (failsAt === 'left') await fail();
      await field.click();
      if (failsAt === 'entered') await fail();
      await page.keyboard.press('ControlOrMeta+a');
      if (failsAt === 'selected') await fail();
      for (const [i, key] of [...typed].entries()) {
        await page.keyboard.type(key);
        if (failsAt === i + 1) await fail();
      }
      await expect(field).toHaveText(typed);
      await page.keyboard.press('Tab');

      await page.waitForTimeout(500);
      await expect(field).toHaveText(typed);
      const saved = await page.evaluate(async (id) => (await window.__PLAYWRIGHT_UTILS__.demoApi.getEntry(id))!.note, entryId);
      expect(saved.en.spans.map(({text}) => text).join('')).toBe(typed);
    });
  }
});
