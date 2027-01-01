import {expect, test} from '@playwright/test';
import {DemoProjectPage} from './demo-project.page';

test('what Help & More opens is on the screen of a phone', async ({page}) => {
  await page.setViewportSize({width: 390, height: 420});
  await new DemoProjectPage(page).goto();
  await page.getByRole('button', {name: 'Toggle Sidebar'}).first().click();
  const sidebar = page.getByRole('dialog', {name: 'Sidebar'});
  await sidebar.getByRole('button', {name: 'Help & More'}).click();
  await expect(sidebar.getByRole('button', {name: 'Updates'})).toBeInViewport({ratio: 1});
  await expect(sidebar.getByRole('button', {name: 'Feedback & Support'})).toBeInViewport({ratio: 1});
});
