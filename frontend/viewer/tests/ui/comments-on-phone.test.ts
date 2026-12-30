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
  // Both in the header and in the empty panel would be twice. Who isn't signed in can have none.
  expect(await page.getByRole('button', {name: /^(Start a conversation|Conversation)$/}).count()).toBeLessThan(2);

  const grip = (await page.locator('[data-slot="resizable-handle"] div').boundingBox())!;
  // The row with the title and the button for a new conversation
  const header = page.getByRole('heading', {name: 'Comments'}).locator('xpath=../..');
  const {y} = (await header.boundingBox())!;
  expect(grip.y + grip.height).toBeLessThanOrEqual(y);

  await page.mouse.move(grip.x + grip.width / 2, grip.y + grip.height / 2);
  await page.mouse.down();
  await page.mouse.move(grip.x + grip.width / 2, grip.y - 100, {steps: 5});
  await page.mouse.up();
  expect((await header.boundingBox())!.y).toBeLessThan(y - 60);
});
