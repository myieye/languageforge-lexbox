import {expect, test} from '@playwright/test';
import {docsScreenshot} from './docs-screenshot';

// docs/site/fw-lite/add-words.md, which names the buttons by their pictures

test.use({viewport: {width: 390, height: 600}});

test('add words on a phone', async ({page}) => {
  await page.goto('/testing/project-view');
  await expect(page.locator('[role="table"]')).toBeVisible({timeout: 10_000});
  await page.evaluate(() => window.__PLAYWRIGHT_UTILS__.setHasHardwareKeyboard(false));
  await page.getByRole('button', {name: 'Toggle sidebar'}).click();
  await page.getByRole('button', {name: 'Add words'}).click();
  await page.getByRole('button', {name: 'Type a word'}).click();
  await page.getByRole('textbox', {name: 'Word'}).fill('nyumba yathu');
  await page.keyboard.press('Enter');
  await page.keyboard.type('our house');
  await page.keyboard.press('Enter');
  await expect(page.getByRole('region', {name: 'Current word'})).toContainText('our house');
  await page.getByRole('button', {name: 'Type a word'}).click();
  await expect(page.getByRole('textbox', {name: 'Word'})).toHaveCount(0);
  await page.mouse.move(0, 0);
  await docsScreenshot(page, 'add-words');
});
