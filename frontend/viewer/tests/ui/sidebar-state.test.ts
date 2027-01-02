import {expect, test} from '@playwright/test';
import {DemoProjectPage} from './demo-project.page';

test('the sidebar stays closed or open after a reload', async ({page}) => {
  const projectPage = new DemoProjectPage(page);
  await projectPage.goto();
  const sidebar = page.locator('[data-slot="sidebar"]');
  const toggle = page.getByRole('button', {name: 'Toggle sidebar'}).first();
  await expect(sidebar).toHaveAttribute('data-state', 'expanded');

  await toggle.click();
  await expect(sidebar).toHaveAttribute('data-state', 'collapsed');
  await projectPage.goto();
  await expect(sidebar).toHaveAttribute('data-state', 'collapsed');

  await toggle.click();
  await expect(sidebar).toHaveAttribute('data-state', 'expanded');
  await projectPage.goto();
  await expect(sidebar).toHaveAttribute('data-state', 'expanded');
});

test('what Help & more opens is on the screen of a phone', async ({page}) => {
  await page.setViewportSize({width: 390, height: 560});
  await new DemoProjectPage(page).goto();
  await page.getByRole('button', {name: 'Toggle sidebar'}).first().click();
  const sidebar = page.getByRole('dialog', {name: 'Sidebar'});
  await sidebar.getByRole('button', {name: 'Help & more'}).click();
  await expect(sidebar.getByRole('link', {name: 'User guide'})).toBeInViewport({ratio: 1});
});
