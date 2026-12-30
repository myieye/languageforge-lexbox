import {expect, test, type Page} from '@playwright/test';
import {SyncStatus} from '$lib/dotnet-types/generated-types/LexCore/Sync/SyncStatus';
import type {DemoSyncState} from '$project/demo/demo-sync-state';
import {DemoProjectPage} from './demo-project.page';

const noAccess = `You don't have access to this project on Demo server`;
const nothingLost = 'The project and all your changes are still on this device.';
const twoUnsent = `2 changes on this device haven't been sent yet.`;

function setSyncState(page: Page, state: DemoSyncState) {
  return page.evaluate(state => window.__PLAYWRIGHT_UTILS__.setSyncState(state), state);
}

function chip(page: Page) {
  return page.getByRole('button', {name: 'Not syncing'});
}

for (const {name, viewport} of [
  {name: 'desktop', viewport: {width: 1280, height: 720}},
  {name: 'phone', viewport: {width: 390, height: 844}},
]) {
  test.describe(name, () => {
    test.use({viewport});

    test('an open word says that nothing syncs any more, until a sync works again', async ({page}) => {
      const demo = new DemoProjectPage(page);
      await demo.goto();
      await page.getByRole('table').getByRole('row').first().click();
      for (const status of [SyncStatus.Success, SyncStatus.Offline, SyncStatus.NotLoggedIn, SyncStatus.UnknownError]) {
        await setSyncState(page, {status: SyncStatus.NoAccess, unsent: 2});
        await expect(chip(page)).toBeVisible();
        await expect(page.getByRole('status').filter({hasText: 'Not syncing'})).toBeAttached();
        await setSyncState(page, {status, unsent: 2});
        await expect(chip(page)).toBeHidden();
      }

      await setSyncState(page, {status: SyncStatus.NoAccess, unsent: 2});
      await chip(page).click();
      const popover = page.locator('[data-slot="popover-content"]');
      await expect(popover).toBeInViewport({ratio: 1});
      await expect(popover).toContainText(noAccess);
      await expect(popover).toContainText('or the project may have been deleted');
      await expect(popover).toContainText(nothingLost);
      await expect(popover).toContainText('ask a project manager to add you');
      await expect(popover).toContainText(twoUnsent);
      await setSyncState(page, {status: SyncStatus.NoAccess, unsent: 3}); // an edit, and the sync after it
      await expect(popover).toContainText(`3 changes on this device haven't been sent yet.`);
      await page.keyboard.press('Escape');
      await expect(popover).toBeHidden();
      await expect(chip(page)).toBeFocused();

      await setSyncState(page, {status: SyncStatus.Success, unsent: 0});
      await expect(chip(page)).toBeHidden();
    });

    test('the Sync dialog explains it, in the list and the details', async ({page}) => {
      await new DemoProjectPage(page).goto();
      await setSyncState(page, {status: SyncStatus.NoAccess, unsent: 2});
      if (!await page.getByRole('button', {name: 'Sync Changes'}).isVisible()) await page.getByRole('button', {name: 'Toggle Sidebar'}).click();
      await page.getByRole('button', {name: 'Sync Changes No access to this project'}).click();
      const dialog = page.getByRole('dialog', {name: 'Sync Changes'});
      const liteMethod = dialog.getByRole('button', {name: 'Other FieldWorks Lite users'});
      await expect(liteMethod).toContainText('No access to this project');
      await expect(liteMethod).toContainText(twoUnsent);

      await liteMethod.click();
      await expect(dialog.getByText(noAccess)).toBeVisible();
      await expect(dialog.getByText(nothingLost)).toBeVisible();
      await expect(dialog.getByText(twoUnsent)).toBeVisible();
      await expect(dialog.getByText('Sync failed')).toBeHidden();

      await dialog.getByRole('button', {name: 'Try again'}).click();
      await expect(dialog.getByRole('status').filter({hasText: 'It did not work.'})).toBeInViewport();
      await expect(dialog.getByText(noAccess)).toBeVisible();
      await page.waitForTimeout(500); // a notification would come in after the text
      await expect(page.getByText(`Couldn't sync right now`)).toBeHidden();
    });
  });
}
