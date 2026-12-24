import {expect, test, type Page} from '@playwright/test';

import type {IEntry} from '$lib/dotnet-types';
import {DemoProjectPage} from './demo-project.page';

test.describe('An entry changed elsewhere while typing in it', () => {
  let projectPage: DemoProjectPage;
  let entryId: string;
  let headword: string;

  test.beforeEach(async ({page}) => {
    projectPage = new DemoProjectPage(page);
    await projectPage.goto();
    ({entryId, headword} = await projectPage.api.getEntryWithEnglishGloss());
    await projectPage.selectEntryByFilter(headword);
  });

  function changeElsewhere(page: Page, change: {gloss?: string; lexeme?: string}) {
    return page.evaluate(async ({id, change}) => {
      const api = window.__PLAYWRIGHT_UTILS__.demoApi;
      const before = (await api.getEntry(id))!;
      const after: IEntry = structuredClone(before);
      if (change.gloss !== undefined) after.senses[0].gloss.en = change.gloss;
      if (change.lexeme !== undefined) after.lexemeForm.seh = change.lexeme;
      await api.updateEntry(before, after);
    }, {id: entryId, change});
  }

  test('the typed text stays, and the replaced one is shown to copy below the field', async ({page, context, browserName}) => {
    if (browserName === 'chromium') await context.grantPermissions(['clipboard-read', 'clipboard-write']);
    const gloss = await projectPage.entryView.getGlossInput(0, 'Eng');
    await gloss.click();
    await gloss.fill('mine');
    await changeElsewhere(page, {gloss: 'theirs'});

    const note = page.getByRole('status').filter({hasText: 'Your text replaces "theirs"'});
    await expect(note).toBeVisible();
    await expect(gloss).toBeFocused();
    await page.keyboard.type('!');
    await expect(gloss).toHaveValue('mine!');

    await note.getByRole('button', {name: 'Copy'}).click(); // leaves the field
    if (browserName === 'chromium') expect(await page.evaluate(() => navigator.clipboard.readText())).toBe('theirs');
    await expect.poll(() => projectPage.api.getEntryGloss(entryId, 'en')).toBe('mine!');
    await expect(note).toBeVisible();

    await gloss.fill('theirs');
    await expect(note).toBeHidden();
  });

  test('nothing is shown when another field changed', async ({page}) => {
    const gloss = await projectPage.entryView.getGlossInput(0, 'Eng');
    await gloss.fill('mine');
    await changeElsewhere(page, {lexeme: 'changed-lexeme'});
    await expect(await projectPage.entryView.getLexemeInput()).toHaveValue('changed-lexeme');
    await expect(gloss).toHaveValue('mine');
    await expect(page.getByText('somewhere else')).toHaveCount(0);
  });

  test('when it is deleted, the typed text can be copied and comes back with Restore', async ({page}) => {
    const gloss = await projectPage.entryView.getGlossInput(0, 'Eng');
    await gloss.fill('mine');
    await page.evaluate((id) => {
      const api = window.__PLAYWRIGHT_UTILS__.demoApi;
      // The demo doesn't answer like the backend here
      api.getEntry = () => Promise.resolve(undefined as unknown as IEntry);
      api.updateEntry = () => Promise.reject(new Error('Simulated not found'));
      return api.deleteEntry(id);
    }, entryId);
    await expect(page.getByRole('alert').filter({hasText: 'This word was deleted'})).toBeVisible();
    await expect(gloss).toHaveValue('mine');
    await expect(page.locator('[data-sonner-toast]')).toHaveCount(0);

    await gloss.blur();
    const toast = page.locator('[data-sonner-toast]');
    await expect(toast).toContainText('was deleted while you were changing it');
    await expect(toast).toContainText('mine');
    await expect(gloss).toHaveValue('mine');

    await page.evaluate(() => {
      const api = window.__PLAYWRIGHT_UTILS__.demoApi as Partial<typeof window.__PLAYWRIGHT_UTILS__.demoApi>;
      delete api.getEntry; // back to the demo's own
      delete api.updateEntry;
    });
    await page.getByRole('button', {name: 'Restore'}).click();
    await expect(page.getByRole('alert').filter({hasText: 'This word was deleted'})).toBeHidden();
    expect(await projectPage.api.getEntryGloss(entryId, 'en')).toBe('mine');
  });

  test('an example for a meaning that is deleted meanwhile is shown to copy', async ({page}) => {
    await page.getByRole('button', {name: 'Add Example'}).first().click();
    const dialog = page.getByRole('dialog');
    await dialog.locator('[contenteditable="true"]').first().click();
    await page.keyboard.type('my example');
    await page.evaluate(async (id) => {
      const api = window.__PLAYWRIGHT_UTILS__.demoApi;
      await api.deleteSense(id, (await api.getEntry(id))!.senses[0].id);
    }, entryId);
    await expect(page.locator('[data-field-id="gloss"]').filter({visible: true})).toHaveCount(0);
    await dialog.getByRole('button', {name: 'Add Example'}).click();
    const toast = page.locator('[data-sonner-toast]');
    await expect(toast).toContainText('was removed while you were changing it');
    await expect(toast).toContainText('my example');
    await expect(dialog).toBeHidden();
  });
});
