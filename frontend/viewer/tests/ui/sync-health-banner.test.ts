import {expect, test, type Page} from '@playwright/test';
import {DemoProjectPage} from './demo-project.page';
import {LoginState} from '$lib/dotnet-types/generated-types/FwLiteShared/Auth/LoginState';
import type {ISyncHealth} from '$lib/dotnet-types/generated-types/FwLiteShared/Sync/ISyncHealth';

function daysAgo(days: number): string {
  return new Date(Date.now() - days * 24 * 60 * 60 * 1000).toISOString();
}

async function openWithHealth(page: Page, health: ISyncHealth) {
  const projectPage = new DemoProjectPage(page);
  await projectPage.goto();
  await page.evaluate(h => window.__PLAYWRIGHT_UTILS__.setSyncHealth(h), health);
}

function tracked(page: Page) {
  return page.evaluate(() => window.__PLAYWRIGHT_UTILS__.trackedSyncBannerEvents());
}

function syncButton(page: Page) {
  return page.getByRole('button', {name: /^Sync Changes/});
}

function banner(page: Page) {
  return page.getByRole('status').filter({hasText: /device|logged out|Synced|Syncing|server/});
}

test.describe('Sync health banner', () => {
  test('logged out: log in syncs, says so, then goes away', async ({page}) => {
    await openWithHealth(page, {login: LoginState.LoggedOut, localChanges: 3, oldestLocalChange: daysAgo(20)});
    await expect(banner(page)).toContainText(`You're logged out, so your changes aren't being shared with your team. 3 changes are only on this device.`);
    await expect(syncButton(page)).toHaveAccessibleName('Sync Changes: Logged out, 3 changes waiting to sync');

    await page.getByRole('button', {name: 'Log in'}).click();
    await expect(banner(page)).toHaveText('Synced');
    await expect(syncButton(page)).toHaveAccessibleName('Sync Changes: Synced');
    await expect(banner(page)).toBeHidden();
    expect(await tracked(page)).toEqual([
      {banner: 'logged-out', action: 'shown'},
      {banner: 'logged-out', action: 'log-in-clicked'},
    ]);
  });

  test('logging in shows its progress until the sync is done', async ({page}) => {
    await openWithHealth(page, {login: LoginState.LoggedOut, localChanges: 3, oldestLocalChange: daysAgo(20)});
    await page.evaluate(() => {
      window.__PLAYWRIGHT_UTILS__.holdDemoSync('signIn');
      window.__PLAYWRIGHT_UTILS__.holdDemoSync('sync');
    });
    const logIn = page.getByRole('button', {name: 'Log in'});
    await logIn.click();
    await expect(logIn).toHaveClass(/\bloading\b/);
    await page.evaluate(() => window.__PLAYWRIGHT_UTILS__.releaseDemoSync('signIn'));
    await expect(banner(page)).toHaveText('Syncing...');
    await page.evaluate(() => window.__PLAYWRIGHT_UTILS__.releaseDemoSync('sync'));
    await expect(banner(page)).toHaveText('Synced');
  });

  test('unshared changes: sync now shares them', async ({page}) => {
    await openWithHealth(page, {login: LoginState.LoggedIn, localChanges: 1, oldestLocalChange: daysAgo(10)});
    await expect(banner(page)).toContainText('1 change is only on this device. The oldest was made 10 days ago.');
    await page.getByRole('button', {name: 'Sync now'}).click();
    await expect(banner(page)).toHaveText('Synced');
    await expect(banner(page)).toBeHidden();
  });

  test('unshared changes offline: sync now explains the connection is missing', async ({page, context}) => {
    await openWithHealth(page, {login: LoginState.Unknown, localChanges: 4, oldestLocalChange: daysAgo(9)});
    await context.setOffline(true);
    await expect(banner(page)).toContainText(`They'll be shared automatically once you're connected.`);
    await expect(syncButton(page)).toHaveAccessibleName('Sync Changes: Offline, 4 changes waiting to sync');
    await page.getByRole('button', {name: 'Sync now'}).click();
    await expect(banner(page)).toContainText(`Couldn't reach the server. Check your internet connection.`);
    await context.setOffline(false);
    await expect(banner(page)).toContainText('4 changes are only on this device.');
  });

  test('not now hides it for a day', async ({page}) => {
    const health = {login: LoginState.LoggedIn, localChanges: 2, oldestLocalChange: daysAgo(7.1)};
    await openWithHealth(page, health);
    await page.getByRole('button', {name: 'Not now'}).click();
    await expect(banner(page)).toBeHidden();
    expect(await tracked(page)).toEqual([
      {banner: 'unshared', action: 'shown'},
      {banner: 'unshared', action: 'dismissed'},
    ]);
    // Checking again, as on resume, keeps it snoozed
    await page.evaluate(h => window.__PLAYWRIGHT_UTILS__.setSyncHealth(h), health);
    await expect(syncButton(page)).toHaveAccessibleName('Sync Changes: 2 changes waiting to sync');
    await expect(banner(page)).toBeHidden();
  });

  test('changes from this week: no banner', async ({page}) => {
    await openWithHealth(page, {login: LoginState.LoggedIn, localChanges: 2, oldestLocalChange: daysAgo(1)});
    await expect(syncButton(page)).toHaveAccessibleName('Sync Changes: 2 changes waiting to sync');
    await expect(banner(page)).toBeHidden();
  });
});
