import {expect, test} from '@playwright/test';

import {DemoProjectPage} from './demo-project.page';

test('the focus goes to the comments when they open, and back when they close', async ({page}) => {
  await new DemoProjectPage(page).goto();
  await page.evaluate(async () => {
    const utils = window.__PLAYWRIGHT_UTILS__;
    const supportedFeatures = utils.demoApi.supportedFeatures.bind(utils.demoApi);
    Object.assign(utils.demoApi, {
      supportedFeatures: async () => ({...await supportedFeatures(), comments: true, commentWrite: true}),
    });
    await utils.setWrite(true);
  });
  await page.getByRole('row').filter({hasNotText: 'Add to dictionary'}).first().click();
  const comments = page.locator('header').getByRole('button', {name: 'Comments', exact: true});
  await comments.press('Enter');
  const close = page.getByRole('complementary').getByRole('button').first();
  await expect(close).toBeFocused();
  await page.keyboard.press('Enter');
  await expect(close).toHaveCount(0);
  await expect(comments).toBeFocused();
});
