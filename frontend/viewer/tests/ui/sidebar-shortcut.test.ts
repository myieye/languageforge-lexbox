import {expect, test} from '@playwright/test';
import {DemoProjectPage} from './demo-project.page';

test('Ctrl+B toggles the sidebar, but not from a rich-text field, where it is meant as bold', async ({page}) => {
  const projectPage = new DemoProjectPage(page);
  await projectPage.goto();
  await projectPage.entriesList.entryRows.first().click();
  const sidebar = page.locator('[data-slot="sidebar"]');
  await expect(sidebar).toHaveAttribute('data-state', 'expanded');

  const richText = page.locator('[data-field-id="definition"] [contenteditable="true"]').first();
  await richText.click();
  await expect(richText).toBeFocused();
  const html = await richText.innerHTML();
  await page.keyboard.press('ControlOrMeta+b');
  await page.waitForTimeout(300); // time to collapse
  await expect(sidebar).toHaveAttribute('data-state', 'expanded');
  expect(await richText.innerHTML()).toBe(html);

  await page.getByRole('textbox', {name: 'Search'}).click();
  await page.keyboard.press('ControlOrMeta+b');
  await expect(sidebar).toHaveAttribute('data-state', 'collapsed');
});
