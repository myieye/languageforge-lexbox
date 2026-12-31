import {expect, test} from '@playwright/test';
import {DemoProjectPage} from './demo-project.page';

test('writing systems with the same abbreviation can be told apart', async ({page}) => {
  // FieldWorks often gives two writing systems of a language the same one
  await page.route('**/demo-entry-data.ts*', async route => {
    const response = await route.fetch();
    await route.fulfill({response, body: (await response.text()).replaceAll(/(["'])Chw\1/g, '"Sen"')});
  });
  const projectPage = new DemoProjectPage(page);
  await projectPage.goto();
  await projectPage.entriesList.entryRows.first().click();
  const labels = page.locator('[data-field-id="lexemeForm"] label');
  await expect(labels.filter({hasText: /^Sen/})).toHaveText(['Sen (seh)', 'Sen (ny)']);

  await page.getByRole('button', {name: 'Toggle filters'}).click();
  await page.getByRole('button', {name: 'Any writing system'}).click();
  await page.getByRole('option').filter({hasNotText: 'Sen'}).first().click();
  await page.keyboard.press('Escape');
  await expect(page.getByRole('button', {name: 'Sen (seh), Sen (ny)'})).toBeVisible();
  await page.getByRole('button', {name: 'Toggle filters'}).click();

  await page.getByRole('button', {name: 'Dashboard'}).click();
  const titles = page.locator('section').filter({hasText: 'Vernacular writing systems'}).locator('[data-slot="card-title"]');
  await expect(titles).toHaveCount(4);
  await expect(titles.filter({hasText: /Sen/})).toHaveText([/^\s*Sen \(seh\)\s*$/, /^\s*Sen \(ny\)\s*$/]);
  await expect(titles.filter({hasText: /seh/}).filter({hasNotText: 'Sen'})).toHaveText([/^\s*seh\s*$/, /^\s*seh\s*Audio\s*$/]);
});
