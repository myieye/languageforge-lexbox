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

  function changeElsewhere(page: Page, change: {gloss?: string; definition?: string; lexeme?: string}) {
    return page.evaluate(async ({id, change}) => {
      const api = window.__PLAYWRIGHT_UTILS__.demoApi;
      const before = (await api.getEntry(id))!;
      const after: IEntry = structuredClone(before);
      if (change.gloss !== undefined) after.senses[0].gloss.en = change.gloss;
      if (change.definition !== undefined) after.senses[0].definition.en = {spans: [{text: change.definition, ws: 'en'}]};
      if (change.lexeme !== undefined) after.lexemeForm.seh = change.lexeme;
      await api.updateEntry(before, after);
    }, {id: entryId, change});
  }

  function deleteElsewhere(page: Page) {
    return page.evaluate((id) => {
      const api = window.__PLAYWRIGHT_UTILS__.demoApi;
      // The demo doesn't answer like the backend here
      api.getEntry = () => Promise.resolve(undefined as unknown as IEntry);
      api.updateEntry = () => Promise.reject(new Error('Simulated not found'));
      return api.deleteEntry(id);
    }, entryId);
  }

  test('the typed text stays, and the replaced one is shown to copy below the field', async ({page, context, browserName}) => {
    if (browserName === 'chromium') await context.grantPermissions(['clipboard-read', 'clipboard-write']);
    const gloss = await projectPage.entryView.getGlossInput(0, 'Eng');
    await gloss.click();
    await gloss.fill('mine');
    // Screen readers announce a change in a status, but often not a new one
    const statuses = await page.locator('[role="status"]').count();
    await changeElsewhere(page, {gloss: 'theirs'});

    const note = page.getByRole('status').filter({hasText: 'Your text replaces "theirs"'});
    await expect(note).toBeVisible();
    await expect(page.locator('[role="status"]')).toHaveCount(statuses);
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

  test('a change that arrives after leaving the field, before the save, is kept or named', async ({page}) => {
    const gloss = await projectPage.entryView.getGlossInput(0, 'Eng');
    await gloss.fill('mine');
    // Somebody else's save is stored while this one is on its way
    await page.evaluate((id) => {
      const api = window.__PLAYWRIGHT_UTILS__.demoApi;
      const [update, updateIfUnchanged] = [api.updateEntry.bind(api), api.updateEntryIfUnchanged.bind(api)];
      let theirs: Promise<IEntry> | undefined;
      const saveTheirs = () => theirs ??= (async () => {
        const before = (await api.getEntry(id))!;
        const after: IEntry = structuredClone(before);
        after.senses[0].gloss.en = 'theirs';
        return update(before, after);
      })();
      api.updateEntry = async (before, after) => (await saveTheirs(), update(before, after));
      api.updateEntryIfUnchanged = async (before, after) => (await saveTheirs(), updateIfUnchanged(before, after));
    }, entryId);
    await gloss.blur();

    const storedOrShown = async () => [await projectPage.api.getEntryGloss(entryId, 'en'), await page.locator('body').innerText()].join(' ');
    await expect.poll(storedOrShown).toContain('mine');
    await expect.poll(storedOrShown).toContain('theirs');
  });

  test('the note is there for formatted text too', async ({page}) => {
    await page.locator('[data-field-id="definition"] [contenteditable="true"]').first().click();
    await page.keyboard.type('mine');
    await changeElsewhere(page, {definition: 'their definition'});
    await expect(page.getByRole('status')).toContainText('Your text replaces "their definition"');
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
    await deleteElsewhere(page);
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

  for (const {what, field} of [
    {what: 'Add Meaning', field: '[data-field-id="definition"]'},
    {what: 'Add Example', field: '[data-field-id="sentence"]'},
  ]) {
    test(`when it is deleted, the text in the ${what} dialog stays, and can be copied`, async ({page}) => {
      await page.getByRole('button', {name: what}).first().click();
      const dialog = page.getByRole('dialog');
      const input = dialog.locator(`${field} [contenteditable="true"]`).first();
      await input.click();
      await page.keyboard.type('my text');
      await deleteElsewhere(page);
      await expect(page.getByText('This word was deleted')).toBeVisible();
      await expect(input).toHaveText('my text');
      await expect(input).toBeFocused();

      await dialog.getByRole('button', {name: what}).click();
      const toast = page.locator('[data-sonner-toast]');
      await expect(toast).toContainText('was deleted while you were changing it');
      await expect(toast).toContainText('my text');
      await expect(dialog).toBeHidden();
      await expect(page.getByRole('button', {name: what})).toHaveCount(0);
    });
  }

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
    await expect(toast).toContainText('was removed or moved while you were changing it');
    await expect(toast).toContainText('my example');
    await expect(dialog).toBeHidden();
  });
});
