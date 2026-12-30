import {expect, test, type Locator, type Page} from '@playwright/test';
import {DemoProjectPage} from './demo-project.page';

async function openNewEntryDialog(page: Page): Promise<Locator> {
  await page.getByRole('button', {name: /new (entry|word)/i}).first().click();
  const dialog = page.getByRole('dialog');
  await expect(textIn(dialog, 'lexemeForm').first()).toBeFocused();
  return dialog;
}

function textIn(dialog: Locator, field: string): Locator {
  return dialog.locator(`[data-field-id="${field}"]`).getByRole('textbox');
}

test.describe('The new word dialog with the keyboard', () => {
  test('the focus stays with the meaning when it is removed and added again', async ({page}) => {
    await new DemoProjectPage(page).goto();
    const dialog = await openNewEntryDialog(page);

    await dialog.getByRole('button', {name: 'Remove meaning'}).press('Enter');
    const add = dialog.getByRole('button', {name: /^add meaning$/i});
    await expect(add).toBeFocused();
    await expect(textIn(dialog, 'gloss')).toHaveCount(0);
    await add.press('Enter');
    await expect(textIn(dialog, 'gloss').first()).toBeFocused();
  });
});
