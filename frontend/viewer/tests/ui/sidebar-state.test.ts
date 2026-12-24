import {expect, test} from '@playwright/test';
import {DemoProjectPage} from './demo-project.page';

test('the sidebar stays closed or open after a reload', async ({page}) => {
  const projectPage = new DemoProjectPage(page);
  await projectPage.goto();
  const sidebar = page.locator('[data-slot="sidebar"]');
  const toggle = page.getByRole('button', {name: 'Toggle Sidebar'}).first();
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
