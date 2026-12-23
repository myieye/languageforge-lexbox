import {expect, test, type Page} from '@playwright/test';
import {SyncStatus} from '$lib/dotnet-types/generated-types/LexCore/Sync/SyncStatus';
import type {DemoSyncState} from '$project/demo/demo-sync-state';
import {DemoProjectPage} from './demo-project.page';

const allSent = 'All changes on this device have been sent.';
const threeUnsent = `3 changes on this device haven't been sent yet.`;

async function openSyncDialog(page: Page, state: DemoSyncState) {
  await new DemoProjectPage(page).goto();
  await page.evaluate(state => window.__PLAYWRIGHT_UTILS__.setSyncState(state), state);
  const sidebarButton = page.getByRole('button', {name: 'Sync Changes'});
  // On a phone the sidebar is behind the menu button
  if (!await sidebarButton.isVisible()) await page.getByRole('button', {name: 'Toggle Sidebar'}).click();
  await sidebarButton.click();
  const dialog = page.getByRole('dialog', {name: 'Sync Changes'});
  await expect(dialog).toBeVisible();
  return dialog;
}

for (const {name, viewport} of [
  {name: 'desktop', viewport: {width: 1280, height: 720}},
  {name: 'phone', viewport: {width: 390, height: 844}},
]) {
  test.describe(name, () => {
    test.use({viewport});

    test('a failed sync says what was not sent, in the list and the details', async ({page}, testInfo) => {
      const dialog = await openSyncDialog(page, {status: SyncStatus.UnknownError, unsent: 3});
      const liteMethod = dialog.getByRole('button', {name: 'Other FieldWorks Lite users'});
      await expect(liteMethod).toContainText('Sync failed');
      await expect(liteMethod).toContainText(threeUnsent);
      await page.screenshot({path: testInfo.outputPath('list.png')});

      await liteMethod.click();
      await expect(dialog.getByText('Sync failed')).toBeVisible();
      await expect(dialog.getByText(threeUnsent)).toBeVisible();
      await expect(dialog.getByRole('button', {name: 'Try again'})).toBeEnabled();
      await page.screenshot({path: testInfo.outputPath('details.png')});
    });

    test('offline still says what was not sent', async ({page}, testInfo) => {
      const dialog = await openSyncDialog(page, {status: SyncStatus.Offline, unsent: 3});
      await dialog.getByRole('button', {name: 'Other FieldWorks Lite users'}).click();
      await expect(dialog.getByText('Offline', {exact: true})).toBeVisible();
      await expect(dialog.getByText(threeUnsent)).toBeVisible();
      await page.screenshot({path: testInfo.outputPath('offline.png')});
    });

    test('says so when everything was sent', async ({page}, testInfo) => {
      const dialog = await openSyncDialog(page, {status: SyncStatus.Success, unsent: 0, toReceive: 0});
      const liteMethod = dialog.getByRole('button', {name: 'Other FieldWorks Lite users'});
      await expect(liteMethod).toContainText(allSent);
      await page.screenshot({path: testInfo.outputPath('list.png')});
      await liteMethod.click();
      await expect(dialog.getByText('Up to date')).toBeVisible();
      await expect(dialog.getByText(allSent)).toBeVisible();
      await page.screenshot({path: testInfo.outputPath('details.png')});
    });
  });
}
