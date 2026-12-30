import {expect, test, type Page} from '@playwright/test';
import {SyncStatus} from '$lib/dotnet-types/generated-types/LexCore/Sync/SyncStatus';
import type {DemoSyncState} from '$project/demo/demo-sync-state';
import {DemoProjectPage} from './demo-project.page';

const allSent = 'All changes on this device have been sent.';
const threeUnsent = `3 changes on this device haven't been sent yet.`;

async function openSyncDialog(page: Page, state: DemoSyncState) {
  await new DemoProjectPage(page).goto();
  await page.evaluate(state => window.__PLAYWRIGHT_UTILS__.setSyncState(state), state);
  const sidebarButton = page.getByRole('button', {name: 'Sync changes'});
  // On a phone the sidebar is behind the menu button
  if (!await sidebarButton.isVisible()) await page.getByRole('button', {name: 'Toggle sidebar'}).click();
  await sidebarButton.click();
  const dialog = page.getByRole('dialog', {name: 'Sync changes'});
  await expect(dialog).toBeVisible();
  return dialog;
}

for (const {name, viewport} of [
  {name: 'desktop', viewport: {width: 1280, height: 720}},
  {name: 'phone', viewport: {width: 390, height: 844}},
]) {
  test.describe(name, () => {
    test.use({viewport});

    test('a failed sync says what was not sent, in the list and the details', async ({page}) => {
      const dialog = await openSyncDialog(page, {status: SyncStatus.UnknownError, unsent: 3});
      const liteMethod = dialog.getByRole('button', {name: 'Other FieldWorks Lite users'});
      await expect(liteMethod).toContainText('Sync failed');
      await expect(liteMethod).toContainText(threeUnsent);

      await liteMethod.click();
      await expect(dialog.getByText('Sync failed')).toBeVisible();
      await expect(dialog.getByText(threeUnsent)).toBeVisible();
      await dialog.getByRole('button', {name: 'Try again'}).click();
      await expect(dialog.getByRole('status').filter({hasText: 'It did not work.'})).toBeInViewport();
      await expect(dialog.getByRole('button', {name: 'Try again'})).toBeEnabled();
    });

    test('offline still says what was not sent', async ({page}) => {
      const dialog = await openSyncDialog(page, {status: SyncStatus.Offline, unsent: 3});
      await dialog.getByRole('button', {name: 'Other FieldWorks Lite users'}).click();
      await expect(dialog.getByText('Offline', {exact: true})).toBeVisible();
      await expect(dialog.getByText(threeUnsent)).toBeVisible();
    });

    test('says so when everything was sent', async ({page}) => {
      const dialog = await openSyncDialog(page, {status: SyncStatus.Success, unsent: 0, toReceive: 0});
      const liteMethod = dialog.getByRole('button', {name: 'Other FieldWorks Lite users'});
      await expect(liteMethod).toContainText(allSent);
      await liteMethod.click();
      await expect(dialog.getByText('Up to date')).toBeVisible();
      await dialog.getByRole('button', {name: 'Sync now'}).click();
      await expect(dialog.getByText(/^Finished at .*\.$/)).toBeInViewport();
      await expect(dialog.getByText(allSent)).toBeVisible();
    });
  });
}

for (const {status, hasNoServer, unsent, color, says} of [
  {status: SyncStatus.Success, unsent: 0, color: 'bg-green-500', says: 'Synced'},
  {status: SyncStatus.Success, unsent: 3, color: 'bg-amber-500', says: threeUnsent},
  {status: SyncStatus.NoServer, unsent: 0, color: 'bg-muted-foreground', says: 'No server configured'},
  {status: SyncStatus.NoServer, hasNoServer: true, unsent: 0, color: 'bg-muted-foreground', says: 'Only on this device'},
  {status: SyncStatus.Offline, unsent: 3, color: 'bg-red-500', says: 'Offline'},
]) {
  test(`the sidebar's dot is ${color} and says "${says}" with status ${status} and ${unsent} unsent`, async ({page}) => {
    await new DemoProjectPage(page).goto();
    await page.evaluate(state => window.__PLAYWRIGHT_UTILS__.setSyncState(state), {status, hasNoServer, unsent});
    const button = page.getByRole('button', {name: 'Sync changes'});
    await expect(button).toHaveAccessibleName(`Sync changes ${says}`);
    await expect(button.getByTitle(says)).toHaveClass(new RegExp(`(^| )${color}( |$)`));
  });
}

test("the sidebar's dot claims nothing before the first result, and counts again after every sync", async ({page}) => {
  await new DemoProjectPage(page).goto();
  await page.evaluate(() => window.__PLAYWRIGHT_UTILS__.setSyncState({unsent: 0}));
  const button = page.getByRole('button', {name: 'Sync changes'});
  await expect(button).toHaveAccessibleName('Sync changes Sync status unknown');

  for (const {unsent, says} of [{unsent: 0, says: 'Synced'}, {unsent: 3, says: threeUnsent}, {unsent: 0, says: 'Synced'}]) {
    await page.evaluate(state => window.__PLAYWRIGHT_UTILS__.setSyncState(state), {status: SyncStatus.Success, unsent});
    await expect(button).toHaveAccessibleName(`Sync changes ${says}`);
  }
});

test("the sidebar's dot stops saying Synced when an edit gets no answer from the server", async ({page}) => {
  await new DemoProjectPage(page).goto();
  const button = page.getByRole('button', {name: 'Sync changes'});
  await page.evaluate(async status => {
    const {demoApi, setSyncState} = window.__PLAYWRIGHT_UTILS__;
    const state = {status, unsent: 0};
    await setSyncState(state);
    // Edits whose sync never ends
    setInterval(() => {
      state.unsent = 3;
      void demoApi.getEntries().then(([entry]) => demoApi.updateEntry(entry, entry));
    }, 1000);
  }, SyncStatus.Success);
  await expect(button).toHaveAccessibleName('Sync changes Synced');
  await expect(button).toHaveAccessibleName(`Sync changes ${threeUnsent}`, {timeout: 15_000});
});
