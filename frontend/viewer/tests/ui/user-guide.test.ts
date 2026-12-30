import {expect, test} from '@playwright/test';
import {openHome} from './home-fakes';

test('User guide opens the page about what is on the screen', async ({page}) => {
  await page.goto('/testing/project-view/browse');
  const sidebar = page.locator('[data-sidebar="content"]');
  await sidebar.getByRole('button', {name: 'Help & more'}).click();
  const guide = sidebar.getByRole('link', {name: 'User guide'});
  await expect(guide).toHaveAttribute('href', 'https://docs.lexbox.org/fw-lite/');
  await sidebar.getByRole('button', {name: 'Tasks'}).click();
  await expect(guide).toHaveAttribute('href', 'https://docs.lexbox.org/fw-lite/tasks');

  await page.context().route('https://docs.lexbox.org/**', route => route.fulfill({body: 'The guide'}));
  const opened = page.waitForEvent('popup');
  await guide.click();
  await expect((await opened).getByText('The guide')).toBeVisible();
  await expect(page).toHaveURL(/\/tasks$/);
});

test('User guide opens from the menu of the home screen', async ({page}) => {
  await openHome(page);
  await page.context().route('https://docs.lexbox.org/**', route => route.fulfill({body: 'The guide'}));
  await page.locator('header button:has(.i-mdi-dots-vertical)').click();
  const opened = page.waitForEvent('popup');
  await page.getByRole('menuitem', {name: 'User guide'}).click();
  await expect(await opened).toHaveURL('https://docs.lexbox.org/fw-lite/');
});
