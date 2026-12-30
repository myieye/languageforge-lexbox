import {expect, test} from '@playwright/test';

import {STORAGE_KEY as RELEASE_CHANNEL_KEY} from '../../src/lib/feature-flags/feature-flags';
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

test('the focus goes back to the meaning whose comments were opened', async ({page}) => {
  await page.addInitScript((key) => localStorage.setItem(key, 'comment-on-meaning'), RELEASE_CHANNEL_KEY);
  await new DemoProjectPage(page).goto();
  await page.evaluate(() => window.__PLAYWRIGHT_UTILS__.enableComments());
  await page.getByRole('row').filter({hasNotText: 'Add to dictionary'}).first().click();
  const meaning = page.getByRole('button', {name: /^Comment on meaning/}).first();
  await meaning.press('Enter');
  await expect(page.getByPlaceholder('Start a conversation...')).toBeFocused();
  await page.getByRole('complementary').getByRole('button').first().press('Enter');
  await expect(page.getByPlaceholder('Start a conversation...')).toHaveCount(0);
  await expect(meaning).toBeFocused();
});
