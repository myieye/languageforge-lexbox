import {expect, test, type Locator} from '@playwright/test';

import {DemoProjectPage} from './demo-project.page';
import {ViewBase} from '$lib/dotnet-types/generated-types/MiniLcm/Models/ViewBase';

/** Add meaning / Add example dialogs: what blocks a submit and what doesn't add the draft. Saving is covered in entry-edit-persists. */
test.describe('Add sense/example dialog', () => {
  let projectPage: DemoProjectPage;
  let entryId: string;
  let initialSenseCount: number;

  test.beforeEach(async ({page}) => {
    projectPage = new DemoProjectPage(page);
    await projectPage.goto();
    const entry = await projectPage.api.getEntryAtIndex(15);
    entryId = entry.entryId;
    initialSenseCount = entry.senseCount;
    await projectPage.selectEntryByFilter(entry.headword);
  });

  async function expectNoSenseAdded(): Promise<void> {
    expect(await projectPage.entryView.getSenseCount()).toBe(initialSenseCount);
    await projectPage.entryView.waitForEntrySaved();
    expect(await projectPage.api.getEntrySenseCount(entryId)).toBe(initialSenseCount);
  }

  // Two tests, because opening both dialogs takes WebKit in CI close to the 30 s a test gets
  test('adding an empty sense is blocked with a message', async ({page}) => {
    await projectPage.entryView.addSenseButton.click();
    const dialog = page.getByRole('dialog');
    await dialog.getByRole('button', {name: /add (sense|meaning)/i}).click();
    await expect(dialog.getByText('Gloss or Definition is required')).toBeVisible();
    await dialog.getByRole('button', {name: 'Cancel'}).click();
    await expect(dialog).toBeHidden();

    await expectNoSenseAdded();
  });

  test('adding an empty example is blocked with a message', async ({page}) => {
    const dialog = page.getByRole('dialog');
    await page.getByRole('button', {name: 'Add example'}).first().click();
    await dialog.getByRole('button', {name: 'Add example'}).click();
    await expect(dialog.getByText('Sentence is required')).toBeVisible();

    await expectNoSenseAdded();
  });

  async function useViewWithSenseFields(name: string, senseField: string): Promise<void> {
    const {page} = projectPage;
    await page.evaluate(({name, senseField, base}) => window.__PLAYWRIGHT_UTILS__.addCustomView({
      id: crypto.randomUUID(),
      name,
      base,
      entryFields: [{fieldId: 'lexemeForm'}],
      senseFields: [{fieldId: senseField}],
      exampleFields: [{fieldId: 'sentence'}],
    }), {name, senseField, base: ViewBase.FwLite});
    await page.getByRole('button').filter({has: page.locator('.i-mdi-layers')}).first().click();
    await page.getByRole('radio', {name: `${name} (Lite)`}).click();
    await page.keyboard.press('Escape');
  }

  test('a view without gloss or definition still needs some field filled in', async ({page}) => {
    await useViewWithSenseFields('Grammar only', 'partOfSpeechId');

    await projectPage.entryView.addSenseButton.click();
    const dialog = page.getByRole('dialog');
    await expect(dialog.locator('[data-field-id="gloss"]')).toBeHidden();
    await dialog.getByRole('button', {name: /add (sense|meaning)/i}).click();
    await expect(dialog.getByText('Fill in at least one field')).toBeVisible();
    await dialog.getByRole('button', {name: 'Cancel'}).click();
    await expect(dialog).toBeHidden();

    await expectNoSenseAdded();
  });

  test('a pictures-only view adds a blank sense to put a picture on, without an empty dialog', async ({page}) => {
    await useViewWithSenseFields('Pictures only', 'pictures');
    const pictureFields = page.locator('[data-field-id="pictures"]');
    await expect(pictureFields).toHaveCount(initialSenseCount);

    await projectPage.entryView.addSenseButton.click();
    await expect(pictureFields).toHaveCount(initialSenseCount + 1);
    await expect(page.getByRole('dialog')).toBeHidden();

    await projectPage.entryView.waitForEntrySaved();
    expect(await projectPage.api.getEntrySenseCount(entryId)).toBe(initialSenseCount + 1);
  });

  test('a draft kept in another view is not added by a pictures-only view, and stays', async ({page}) => {
    const dialog = page.getByRole('dialog');
    const glossInput = dialog.locator('[data-field-id="gloss"] input').first();
    await projectPage.entryView.addSenseButton.click();
    await glossInput.fill('kept-for-later');
    await page.keyboard.press('Escape');
    await expect(dialog).toBeHidden();

    await useViewWithSenseFields('Pictures only', 'pictures');
    await projectPage.entryView.addSenseButton.click();
    await expect(page.locator('[data-field-id="pictures"]')).toHaveCount(initialSenseCount + 1);
    await projectPage.entryView.waitForEntrySaved();
    expect(await projectPage.api.getEntrySenseCount(entryId)).toBe(initialSenseCount + 1);
    expect(JSON.stringify(await projectPage.api.getEntry(entryId))).not.toContain('kept-for-later');

    await useViewWithSenseFields('Glosses only', 'gloss');
    await projectPage.entryView.addSenseButton.click();
    await expect(glossInput).toHaveValue('kept-for-later');
  });

  test('a double tap adds only one blank sense', async ({page}) => {
    await useViewWithSenseFields('Pictures only', 'pictures');
    await page.setViewportSize({width: 390, height: 800});

    const addSenseFab = page.getByRole('button', {name: /^add (sense|meaning)$/i});
    await addSenseFab.click();
    await addSenseFab.click();
    await projectPage.entryView.waitForEntrySaved();
    expect(await projectPage.api.getEntrySenseCount(entryId)).toBe(initialSenseCount + 1);

    // the button works again once the new sense is no longer highlighted
    await expect(page.locator('.highlight')).toHaveCount(0);
    await addSenseFab.click();
    await expect(page.locator('[data-field-id="pictures"]')).toHaveCount(initialSenseCount + 2);
  });

  const cancelPaths: Record<string, (dialog: Locator) => Promise<void>> = {
    'clicking Cancel': (dialog) => dialog.getByRole('button', {name: 'Cancel'}).click(),
    // the gloss input still has focus, so it commits while the dialog closes
    'pressing Escape': (dialog) => dialog.page().keyboard.press('Escape'),
    'pressing Enter on Cancel': async (dialog) => {
      await dialog.getByRole('button', {name: 'Cancel'}).focus();
      await dialog.page().keyboard.press('Enter');
    },
  };
  for (const [path, cancel] of Object.entries(cancelPaths)) {
    test(`${path} does not add the draft sense`, async ({page}) => {
      const pageErrors: Error[] = [];
      page.on('pageerror', error => pageErrors.push(error));

      await projectPage.entryView.addSenseButton.click();
      const dialog = page.getByRole('dialog');
      await expect(dialog).toBeVisible();
      const glossInput = dialog.locator('[data-field-id="gloss"] input').first();
      await glossInput.fill('discarded-sense');
      await expect(glossInput).toHaveValue('discarded-sense');
      await cancel(dialog);
      await expect(dialog).toBeHidden();

      await expectNoSenseAdded();
      expect(pageErrors).toEqual([]);
    });
  }
});
