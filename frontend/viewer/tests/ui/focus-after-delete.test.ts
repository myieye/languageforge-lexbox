import {expect, test, type Locator, type Page} from '@playwright/test';

import {DemoProjectPage} from './demo-project.page';

test.describe('Focus after deleting', () => {
  test.beforeEach(async ({page}) => {
    await new DemoProjectPage(page).goto();
    await page.getByRole('row').filter({hasNotText: 'Add to dictionary'}).first().click();
    await expect(page.getByRole('button', {name: 'Add Example'}).first()).toBeVisible();
  });

  async function deleteWithKeyboard(page: Page, deleteButton: Locator) {
    await deleteButton.focus();
    await page.keyboard.press('Enter');
    const dialog = page.getByRole('alertdialog');
    await expect(dialog).toBeVisible();
    await dialog.getByRole('button', {name: /^Delete/}).press('Enter');
    await expect(dialog).toHaveCount(0);
  }

  function headerButton(page: Page, heading: RegExp) {
    return page.getByRole('heading', {name: heading}).locator('..').getByRole('button').last();
  }

  test('an example leaves it on the button to add one', async ({page}) => {
    const count = await page.getByRole('heading', {name: /^Example/}).count();
    await deleteWithKeyboard(page, headerButton(page, /^Example 1/));
    await expect(page.getByRole('heading', {name: /^Example/})).toHaveCount(count - 1);
    await expect(page.getByRole('button', {name: 'Add Example'}).first()).toBeFocused();
  });

  test('a meaning leaves it on the button to add one', async ({page}) => {
    await deleteWithKeyboard(page, headerButton(page, /^Meaning 1/));
    await expect(page.getByRole('heading', {name: /^Meaning/})).toHaveCount(0);
    await expect(page.getByRole('button', {name: 'Add Meaning'})).toBeFocused();
  });
});
