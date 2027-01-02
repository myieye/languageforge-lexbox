import {expect, test} from '@playwright/test';
import {DemoProjectPage} from './demo-project.page';

for (const [screen, viewport] of [
  ['a desktop', {width: 1280, height: 720}],
  ['a phone', {width: 390, height: 664}],
] as const) {
  test(`the errors of a refused save leave the buttons of the dialog free on ${screen}`, async ({page}) => {
    await new DemoProjectPage(page).goto();
    await page.evaluate(() => {
      const {demoApi} = window.__PLAYWRIGHT_UTILS__;
      const createEntry = demoApi.createEntry.bind(demoApi);
      let calls = 0;
      demoApi.createEntry = async (...args) => {
        if (++calls <= 2) throw new Error(`refused ${calls}`);
        return await createEntry(...args);
      };
    });
    await page.getByRole('button', {name: 'New Word'}).click();
    const dialog = page.getByRole('dialog', {name: 'New Word'});
    await dialog.getByRole('textbox').first().fill('refused-word');
    await page.setViewportSize(viewport);
    const submit = dialog.getByRole('button', {name: 'Add Word'});
    const notifications = page.locator('[data-sonner-toast]');

    for (const attempt of [1, 2]) {
      await submit.click({timeout: 10_000});
      const notification = notifications.filter({hasText: `refused ${attempt}`});
      // It has to arrive first: while it slides in, the buttons are still free
      await expect(notification).toBeInViewport({ratio: 1});
      await notification.evaluate(element => Promise.all(element.getAnimations().map(animation => animation.finished)));
    }
    for (const name of ['Add Word', 'Cancel', 'Close']) {
      await dialog.getByRole('button', {name}).click({trial: true, timeout: 10_000});
    }

    // Both can be read, one below the other
    await notifications.first().hover();
    await expect(async () => {
      const boxes = await Promise.all((await notifications.all()).map(notification => notification.boundingBox()));
      expect(boxes).toHaveLength(2);
      const [upper, lower] = boxes.sort((a, b) => a!.y - b!.y);
      expect(lower!.y).toBeGreaterThanOrEqual(upper!.y + upper!.height);
    }).toPass({timeout: 5_000});

    await page.mouse.move(viewport.width / 2, viewport.height - 5);
    await submit.click({timeout: 10_000});
    await expect(dialog).toBeHidden();
    await expect(notifications).toHaveCount(2);
  });
}

test('a notification stays where it is when the menu opens on a phone', async ({page}) => {
  await page.setViewportSize({width: 390, height: 800});
  await new DemoProjectPage(page).goto();
  await page.evaluate(() => window.postMessage({type: 'notification', message: 'Something happened'}, '*'));
  const notification = page.locator('[data-sonner-toast]').filter({hasText: 'Something happened'});
  await expect(notification).toBeInViewport({ratio: 1});
  await notification.evaluate(element => Promise.all(element.getAnimations().map(animation => animation.finished)));
  const before = (await notification.boundingBox())!;

  await page.getByRole('button', {name: 'Toggle Sidebar'}).first().click();
  const menu = page.locator('[data-slot="sidebar"][data-overlay]');
  await expect(menu).toBeVisible();
  await page.waitForTimeout(600); // the menu slides in
  expect((await notification.boundingBox())!.y).toBeCloseTo(before.y, 0);
  await menu.getByRole('button', {name: 'Browse'}).click({trial: true});
});
