import {expect, test, type Locator} from '@playwright/test';

import {DemoProjectPage} from './demo-project.page';
import {ViewBase} from '$lib/dotnet-types/generated-types/MiniLcm/Models/ViewBase';

const TEST_PNG = Buffer.from(
  'iVBORw0KGgoAAAANSUhEUgAAAGAAAABgCAIAAABt+uBvAAAAjklEQVR42u3QMQ0AAAgDsKlDGJoQiANOriZV0FQPhygQJEiQIEGCBAlCkCBBggQJEiQIQYIECRIkSJAgBAkSJEiQIEGCBCFIkCBBggQJEoQgQYIECRIkSBCCBAkSJEiQIEGCECRIkCBBggQJQpAgQYIECRIkCEGCBAkSJEiQIEEIEiRIkCBBggQhSJCgPwuoEXMcuO2DAAAAAABJRU5ErkJggg==',
  'base64',
);

/** Add Meaning / Add Example dialogs: what blocks a submit and what discards the draft. Saving is covered in entry-edit-persists. */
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

  test('adding an empty sense or example is blocked with a message', async ({page}) => {
    await projectPage.entryView.addSenseButton.click();
    const dialog = page.getByRole('dialog');
    await dialog.getByRole('button', {name: /add (sense|meaning)/i}).click();
    await expect(dialog.getByText('Gloss or Definition is required')).toBeVisible();
    await dialog.getByRole('button', {name: 'Cancel'}).click();
    await expect(dialog).toBeHidden();

    await page.getByRole('button', {name: 'Add Example'}).first().click();
    await dialog.getByRole('button', {name: 'Add Example'}).click();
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

  test('a pictures-only view requires a picture', async ({page}) => {
    await useViewWithSenseFields('Pictures only', 'pictures');

    await projectPage.entryView.addSenseButton.click();
    const dialog = page.getByRole('dialog');
    await expect(dialog.locator('[data-field-id="pictures"]')).toBeVisible();
    await dialog.getByRole('button', {name: /add (sense|meaning)/i}).click();
    await expect(dialog.getByText('Fill in at least one field')).toBeVisible();
    await dialog.getByRole('button', {name: 'Cancel'}).click();
    await expect(dialog).toBeHidden();

    await expectNoSenseAdded();
  });

  test('a picture added in the dialog is saved with the new sense', async ({page}) => {
    await useViewWithSenseFields('Pictures only', 'pictures');

    await projectPage.entryView.addSenseButton.click();
    const addDialog = page.getByRole('dialog', {name: /add (sense|meaning)/i});
    await addDialog.locator('input[type="file"]').setInputFiles({name: 'photo.png', mimeType: 'image/png', buffer: TEST_PNG});
    const pictureDialog = page.getByRole('dialog', {name: 'Add Picture'});
    await pictureDialog.getByRole('button', {name: 'Submit'}).click();
    await expect(pictureDialog).toBeHidden();
    await expect(addDialog.locator('[data-field-id="pictures"] img')).toHaveAttribute('src', /^blob:/);

    // only in the draft so far
    expect(await projectPage.api.getEntrySenseCount(entryId)).toBe(initialSenseCount);

    await addDialog.getByRole('button', {name: /add (sense|meaning)/i}).click();
    await expect(addDialog).toBeHidden();

    await projectPage.entryView.waitForEntrySaved();
    const pictureCounts = await page.evaluate(async (id) => {
      const entry = await window.__PLAYWRIGHT_UTILS__.demoApi.getEntry(id);
      return entry?.senses.map(s => s.pictures?.length ?? 0);
    }, entryId);
    expect(pictureCounts).toHaveLength(initialSenseCount + 1);
    expect(pictureCounts?.at(-1)).toBe(1);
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
    test(`${path} discards the draft sense`, async ({page}) => {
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
