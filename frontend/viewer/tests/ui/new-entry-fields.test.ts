import {expect, test, type Locator, type Page} from '@playwright/test';
import {DemoProjectPage} from './demo-project.page';

async function useView(page: Page, view: string): Promise<void> {
  await page.locator('button:has(.i-mdi-layers)').first().click();
  await page.getByRole('radio', {name: view}).click();
  await page.keyboard.press('Escape');
}

async function openNewEntryDialog(page: Page): Promise<Locator> {
  await page.getByRole('button', {name: /new (entry|word)/i}).first().click();
  const dialog = page.getByRole('dialog');
  await expect(dialog).toBeVisible();
  return dialog;
}

async function shownFields(dialog: Locator): Promise<(string | null)[]> {
  return dialog.locator('[data-field-id]:visible').evaluateAll(fields => fields.map(f => f.getAttribute('data-field-id')));
}

test.describe('New entry fields', () => {
  test('the built-in views show the short set of fields', async ({page}) => {
    await new DemoProjectPage(page).goto();
    const dialog = await openNewEntryDialog(page);
    await expect.poll(() => shownFields(dialog)).toEqual(['lexemeForm', 'citationForm', 'gloss', 'definition', 'partOfSpeechId']);
    await page.keyboard.press('Escape');

    await useView(page, 'FieldWorks Classic');
    await openNewEntryDialog(page);
    await expect.poll(() => shownFields(dialog)).toEqual(['lexemeForm', 'morphType', 'citationForm', 'gloss', 'definition', 'partOfSpeechId']);
  });
});
