import {expect, test, type Frame, type Page} from '@playwright/test';

async function openEntryMenu(app: Page | Frame) {
  await app.waitForFunction(() => window.__PLAYWRIGHT_UTILS__?.demoApi);
  await app.evaluate(() => window.__PLAYWRIGHT_UTILS__.setOpenWithFlex(true));
  await app.getByRole('table').getByRole('row').filter({hasText: /\w/}).first().click({button: 'right'});
  await expect(app.getByRole('menuitem', {name: /^Delete/})).toBeVisible();
}

test('the entry menu offers Open in FieldWorks', async ({page}) => {
  await page.goto('/testing/project-view');
  await openEntryMenu(page);
  await expect(page.getByRole('menuitem', {name: 'Open in FieldWorks'})).toBeVisible();
});

// An embedding app (Paratext) blocks links to FieldWorks, so the item would only close the project and blank the frame.
test('the entry menu hides Open in FieldWorks when embedded in another app', async ({page}) => {
  await page.goto('/testing/project-view');
  await page.setContent('<iframe name="app" src="/testing/project-view" style="width: 1200px; height: 700px"></iframe>');
  await expect.poll(() => page.frame('app')?.url()).toContain('/testing/project-view');
  const app = page.frame('app')!;
  await openEntryMenu(app);
  await expect(app.getByRole('menuitem', {name: 'Open in FieldWorks'})).toHaveCount(0);
});
