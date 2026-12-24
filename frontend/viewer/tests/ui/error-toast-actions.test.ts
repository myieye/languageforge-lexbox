import {expect, test} from '@playwright/test';
import {DemoProjectPage} from './demo-project.page';

test.describe('Error toast buttons', () => {
  test('Reopen is readable after FieldWorks fails to open', async ({page}) => {
    await page.route('**/api/fw/**', (route) => route.fulfill({status: 500}));
    const projectPage = new DemoProjectPage(page);
    await projectPage.goto();
    await page.evaluate(async () => {
      const {demoApi, setWrite} = window.__PLAYWRIGHT_UTILS__;
      const features = await demoApi.supportedFeatures();
      demoApi.supportedFeatures = () => Promise.resolve({...features, openWithFlex: true});
      await setWrite(true); // loads the features again
    });
    await projectPage.entriesList.selectEntryByIndex(0);
    await projectPage.entryView.waitForEntryLoaded();
    await projectPage.entryView.menuButton.first().click();
    await page.getByRole('menuitem', {name: 'Open in FieldWorks'}).click();

    const toast = page.locator('[data-sonner-toast][data-type="error"]');
    const reopen = toast.getByRole('button', {name: 'Reopen'});
    await expect(reopen).toBeVisible();
    // an icon is drawn as a mask, which would hide the label
    await expect(reopen).toHaveCSS('mask-image', 'none');
    await page.evaluate(() => Object.assign(window, {notReloaded: true}));
    await reopen.click();
    await expect.poll(() => page.evaluate(() => 'notReloaded' in window)).toBe(false);
  });

  test('an unexpected error can be copied', async ({page}) => {
    await new DemoProjectPage(page).goto();
    await page.evaluate(() => {
      navigator.clipboard.writeText = () => Promise.resolve();
      setTimeout(() => {
        throw new Error('test error');
      });
    });
    const copy = page.locator('[data-sonner-toast][data-type="error"] [data-button]');
    await expect(copy).toBeVisible();
    const icon = () => copy.evaluate((button) => getComputedStyle(button).maskImage);
    const copyIcon = await icon();
    expect(copyIcon).toContain('url(');
    await copy.click();
    await expect(copy).toHaveClass(/\bcopied\b/);
    // the icon becomes a check mark
    expect(await icon()).toContain('url(');
    expect(await icon()).not.toBe(copyIcon);
  });
});
