import {expect, test} from '@playwright/test';
import {DemoProjectPage} from './demo-project.page';

test.describe('Typing a letter in a menu', () => {
  test('goes to the item that begins with it', async ({page}) => {
    const projectPage = new DemoProjectPage(page);
    await projectPage.goto();
    await projectPage.entriesList.entryRows.first().click();

    await page.locator('[aria-haspopup="menu"]:visible').filter({has: page.locator('.i-mdi-dots-vertical')}).first().press('Enter');
    const items = page.getByRole('menuitem');
    await expect(items.first()).toBeFocused();
    await page.keyboard.press('o');
    await expect(page.getByRole('menuitem', {name: /^open in new window/i})).toBeFocused();
    await expect(page.getByRole('menu')).toHaveCount(1); // the item was not chosen
  });

  test('works in a menu opened with a right click too', async ({page}) => {
    const projectPage = new DemoProjectPage(page);
    await projectPage.goto();
    await projectPage.entriesList.entryRows.nth(1).click({button: 'right'});
    const items = page.getByRole('menuitem');
    await expect(items.first()).toBeVisible();
    await page.keyboard.press('ArrowDown');
    await expect(items.first()).toBeFocused();
    await page.keyboard.press('o');
    await expect(page.getByRole('menuitem', {name: /^open in new window/i})).toBeFocused();
  });
});
