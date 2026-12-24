import {expect, test, type Page} from '@playwright/test';
import type {ICreateEntryOptions} from '$lib/dotnet-types';
import type {IHistoryServiceJsInvokable} from '$lib/dotnet-types/generated-types/FwLiteShared/Services/IHistoryServiceJsInvokable';
import {DemoProjectPage} from './demo-project.page';

// The demo has no history, like a FieldWorks project, so this restores the copy on the screen
test('an entry deleted while it is open can be restored', async ({page}) => {
  const projectPage = new DemoProjectPage(page);
  await projectPage.goto();
  const {entryId, headword} = await projectPage.api.getEntryWithEnglishGloss();
  await projectPage.selectEntryByFilter(headword);

  await page.evaluate((id) => window.__PLAYWRIGHT_UTILS__.demoApi.deleteEntry(id), entryId);
  await expect(page.getByText(/This word was deleted/)).toBeVisible();
  await page.getByRole('button', {name: 'Restore'}).click();

  await expect(page.getByText(/This word was deleted/)).toBeHidden();
  expect(await page.evaluate((id) => window.__PLAYWRIGHT_UTILS__.demoApi.getEntry(id), entryId)).toBeTruthy();
});

/** Deletes the entry and gives the demo a history that can bring it back as it was then. */
async function deleteWithHistory(page: Page, entryId: string) {
  await page.evaluate(async (id) => {
    const {demoApi, setHistoryService} = window.__PLAYWRIGHT_UTILS__;
    const saved = structuredClone((await demoApi.getEntry(id))!);
    let deleted = true;
    // Do what the backend does with a deleted entry
    const [getEntry, updateEntry] = [demoApi.getEntry.bind(demoApi), demoApi.updateEntry.bind(demoApi)];
    demoApi.getEntry = async (entryId) => deleted && entryId === id ? undefined! : getEntry(entryId);
    demoApi.updateEntry = (before, after) => deleted ? Promise.reject(new Error('Not found')) : updateEntry(before, after);
    setHistoryService({
      getDeletedEntry: () => Promise.resolve(deleted ? {entry: saved, deletionSynced: true} : undefined),
      restoreEntry: async () => {
        deleted = false;
        return {entry: await demoApi.createEntry(structuredClone(saved), {} as ICreateEntryOptions), leftOut: []};
      },
    } as unknown as IHistoryServiceJsInvokable);
    await demoApi.deleteEntry(id);
  }, entryId);
}

function notSaved(page: Page) {
  return page.locator('[data-sonner-toast]').filter({hasText: /Some of your last changes to ".+" were not saved|(removed or moved|deleted) while you were changing it/});
}

test('text that was typed but not saved when the entry was deleted is kept', async ({page}) => {
  const projectPage = new DemoProjectPage(page);
  await projectPage.goto();
  const {entryId, headword} = await projectPage.api.getEntryWithEnglishGloss();
  await projectPage.selectEntryByFilter(headword);
  const note = page.locator('[data-field-id="note"] [contenteditable="true"]').first();
  await note.click();
  await page.keyboard.press('End');
  await page.keyboard.type('typed-unsaved');
  await expect(note).toContainText('typed-unsaved');

  await deleteWithHistory(page, entryId);
  await expect(page.getByText(/This word was deleted/)).toBeVisible();
  await page.getByRole('button', {name: 'Restore'}).click();

  await expect(page.getByText(/This word was deleted/)).toBeHidden();
  await expect(note).toContainText('typed-unsaved');
  await expect.poll(() => page.evaluate(async (id) => JSON.stringify((await window.__PLAYWRIGHT_UTILS__.demoApi.getEntry(id))?.note), entryId))
    .toContain('typed-unsaved');
  await expect(notSaved(page)).toHaveCount(0);
});

test('only what was saved by restoring the entry is no longer reported as not saved', async ({page}) => {
  const projectPage = new DemoProjectPage(page);
  await projectPage.goto();
  const {entryId, headword} = await projectPage.api.getEntryWithEnglishGloss();
  await projectPage.selectEntryByFilter(headword);

  // Typed in a meaning that is deleted elsewhere, so restoring the entry doesn't save it
  await page.locator('[data-field-id="gloss"] input').first().fill('lost-gloss');
  await page.evaluate(async (id) => {
    const {demoApi} = window.__PLAYWRIGHT_UTILS__;
    await demoApi.deleteSense(id, (await demoApi.getEntry(id))!.senses[0].id);
  }, entryId);
  await expect(notSaved(page)).toContainText('lost-gloss');

  const note = page.locator('[data-field-id="note"] [contenteditable="true"]').first();
  await note.click();
  await page.keyboard.type('typed-unsaved');
  await deleteWithHistory(page, entryId);
  await expect(page.getByText(/This word was deleted/)).toBeVisible();
  await projectPage.entriesList.searchInput.click(); // leaving the field saves it
  await expect(notSaved(page)).toHaveCount(2);

  await page.getByRole('button', {name: 'Restore'}).click();
  await expect(notSaved(page)).toHaveCount(1);
  await expect(notSaved(page)).toContainText('lost-gloss');
});

test('an entry that was deleted before it is opened can be restored', async ({page}) => {
  const projectPage = new DemoProjectPage(page);
  await projectPage.goto();
  const {entryId, headword} = await projectPage.api.getEntryWithEnglishGloss();
  await projectPage.selectEntryByFilter(headword);
  await page.getByRole('button', {name: 'Dashboard'}).click();
  await expect(page).not.toHaveURL(/entryId=/);
  await deleteWithHistory(page, entryId);
  await page.goBack();

  await expect(page.getByText(/This word was deleted/)).toBeVisible();
  await expect(page.getByRole('heading', {name: headword})).toBeVisible();
  await expect(page.getByText(/may be gone/)).toBeVisible();
  await page.getByRole('button', {name: 'Restore'}).click();

  await expect(page.getByText(/This word was deleted/)).toBeHidden();
  await projectPage.entryView.waitForEntryLoaded();
});

test.describe('on a phone', () => {
  test.use({viewport: {width: 390, height: 844}});

  test('a link to a word that is not in the project says so and can be closed', async ({page}) => {
    const projectPage = new DemoProjectPage(page);
    await projectPage.goto();
    const {headword} = await projectPage.api.getEntryWithEnglishGloss();
    await projectPage.entriesList.filterByText(headword);
    await projectPage.entriesList.entryWithText(headword).click();
    await expect(page).toHaveURL(/entryId=/);
    await page.goto(page.url().replace(/entryId=[^&]+/, 'entryId=11111111-1111-4111-8111-111111111111'));

    await expect(page.getByText('Word not found')).toBeVisible();
    await page.getByRole('button', {name: 'Close'}).click();
    await expect(projectPage.entriesList.entryRows.first()).toBeVisible();
    await expect(page.getByText('Word not found')).toBeHidden();
  });
});
