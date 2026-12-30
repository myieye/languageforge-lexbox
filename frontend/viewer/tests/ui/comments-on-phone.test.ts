import {expect, test} from '@playwright/test';
import {DemoProjectPage} from './demo-project.page';

test.use({viewport: {width: 360, height: 740}, hasTouch: true, isMobile: true});

test('the bar for the height of the comments covers nothing and can be dragged', async ({page}) => {
  await new DemoProjectPage(page).goto();
  await page.evaluate(async () => {
    const utils = window.__PLAYWRIGHT_UTILS__;
    const supportedFeatures = utils.demoApi.supportedFeatures.bind(utils.demoApi);
    Object.assign(utils.demoApi, {
      supportedFeatures: async () => ({...await supportedFeatures(), comments: true, commentWrite: true}),
    });
    await utils.setWrite(true);
  });
  await page.locator('[role="table"] [role="row"]').first().tap();
  await page.getByRole('button', {name: /^Comments/}).first().tap();

  await expect(page.getByText('No open conversations')).toBeVisible();
  const start = page.getByRole('button', {name: /^(Start a conversation|Conversation)$/});
  await expect(start).toHaveCount(1);

  const bar = page.locator('[data-slot="resizable-handle"]');
  const grip = (await bar.locator('div').boundingBox())!;
  const button = (await start.boundingBox())!;
  const title = (await page.getByRole('heading', {name: 'Comments'}).boundingBox())!;
  expect(grip.y + grip.height).toBeLessThanOrEqual(Math.min(button.y, title.y));

  await page.mouse.move(grip.x + grip.width / 2, grip.y + grip.height / 2);
  await page.mouse.down();
  await page.mouse.move(grip.x + grip.width / 2, grip.y - 100, {steps: 5});
  await page.mouse.up();
  expect((await start.boundingBox())!.y).toBeLessThan(button.y - 60);
});
