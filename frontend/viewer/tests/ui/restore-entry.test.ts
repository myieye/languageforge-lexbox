import {expect, test} from '@playwright/test';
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
