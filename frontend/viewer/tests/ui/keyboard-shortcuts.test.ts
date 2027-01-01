import {expect, test} from '@playwright/test';

import {DemoProjectPage} from './demo-project.page';

test.describe('List of keyboard shortcuts', () => {
  test.beforeEach(async ({page}) => {
    await new DemoProjectPage(page).goto();
  });

  test('opens with Ctrl/Cmd+/ and gives the focus back to the field', async ({page}) => {
    await page.getByRole('row').filter({hasNotText: 'Add to dictionary'}).first().click();
    const gloss = page.locator('[data-field-id="gloss"]').getByRole('textbox').first();
    await gloss.focus();
    await page.keyboard.press('ControlOrMeta+/');
    const dialog = page.getByRole('dialog', {name: 'Keyboard shortcuts'});
    await expect(dialog).toBeVisible();
    // The group, and the way to open it
    await expect(dialog.getByRole('heading', {name: 'New word'})).toBeVisible();
    await expect(dialog.getByRole('term').filter({hasText: 'New word'})).toBeVisible();
    await page.keyboard.press('Escape');
    await expect(dialog).toHaveCount(0);
    await expect(gloss).toBeFocused();
  });

  test('opens where / needs Shift, but not on top of another dialog', async ({page}) => {
    function press() {
      return page.evaluate(() => {
      const meta = /Mac/.test(navigator.platform);
      document.activeElement!.dispatchEvent(new KeyboardEvent('keydown', {key: '/', shiftKey: true, ctrlKey: !meta, metaKey: meta, bubbles: true}));
      });
    }
    await page.keyboard.press('ControlOrMeta+e');
    await expect(page.getByRole('heading', {name: 'New Word'})).toBeVisible();
    await press();
    await page.keyboard.press('Escape');
    await expect(page.getByRole('dialog')).toHaveCount(0);
    await press();
    await expect(page.getByRole('dialog', {name: 'Keyboard shortcuts'})).toBeVisible();
  });

  test('is in the menu, without what a reader cannot do', async ({page}) => {
    await page.evaluate(() => window.__PLAYWRIGHT_UTILS__.setWrite(false));
    await page.getByRole('button', {name: 'Help & More'}).click();
    await page.getByRole('button', {name: 'Keyboard shortcuts'}).click();
    const dialog = page.getByRole('dialog', {name: 'Keyboard shortcuts'});
    await expect(dialog.getByText('Search', {exact: true})).toBeVisible();
    await expect(dialog.getByText('New Word')).toHaveCount(0);
  });
});
