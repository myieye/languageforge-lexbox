import {expect, test, type Locator, type Page} from '@playwright/test';
import {DemoProjectPage} from './demo-project.page';
import {fakeProject, openHome} from './home-fakes';

/** The finger stays until the menu is open. No contextmenu event arrives in the emulation, so the menu's own timer opens it. */
async function hold(page: Page, row: Locator, browserName: string) {
  const menu = page.getByRole('menu');
  if (browserName !== 'chromium') {
    // Only Chromium can keep a finger on the screen
    await row.evaluate(element => element.dispatchEvent(new PointerEvent('pointerdown', {pointerType: 'touch', bubbles: true, clientX: 50, clientY: 200})));
    await expect(menu).toBeVisible();
    await row.evaluate((element) => {
      element.dispatchEvent(new PointerEvent('pointerup', {pointerType: 'touch', bubbles: true}));
      element.dispatchEvent(new MouseEvent('click', {bubbles: true, cancelable: true}));
    });
    return;
  }
  const {x, y} = (await row.boundingBox())!;
  const touch = await page.context().newCDPSession(page);
  await touch.send('Input.dispatchTouchEvent', {type: 'touchStart', touchPoints: [{x: x + 50, y: y + 20}]});
  await expect(menu).toBeVisible();
  await touch.send('Input.dispatchTouchEvent', {type: 'touchEnd', touchPoints: []});
}

test.describe('on a phone', () => {
  test.use({hasTouch: true, viewport: {width: 390, height: 844}});

  test('holding a word opens its menu and not the word, and a tap opens the word', async ({page, browserName}) => {
    const project = new DemoProjectPage(page);
    await project.goto();
    const row = project.entriesList.entryRows.nth(1);
    const word = page.locator('[data-field-id="lexemeForm"]');
    await hold(page, row, browserName);
    await page.waitForTimeout(500);
    await expect(word).toBeHidden();
    await expect(page.getByRole('menuitem', {name: 'Delete'})).toBeVisible();

    await page.keyboard.press('Escape');
    await expect(page.getByRole('menu')).toBeHidden();
    await expect(word).toBeHidden();
    await row.tap();
    await expect(word).toBeVisible();
  });

  test('holding a project on the home screen opens its menu and not the project', async ({page, browserName}) => {
    await openHome(page, {local: [fakeProject('Sena 3')]});
    await hold(page, page.getByRole('link', {name: 'Sena 3'}), browserName);
    await page.waitForTimeout(500);
    await expect(page).not.toHaveURL(/project/);
    await expect(page.getByRole('menuitem', {name: 'Delete'})).toBeVisible();
  });
});

test('the menu of a word leaves the mouse and the keyboard alone', async ({page}) => {
  const project = new DemoProjectPage(page);
  await project.goto();
  const [first, second, third] = [0, 1, 2].map(i => project.entriesList.entryRows.nth(i));
  await first.click({button: 'right'});
  await expect(page.getByRole('menu')).toBeVisible();
  await page.keyboard.press('Escape');
  await expect(page.getByRole('menu')).toBeHidden();
  await second.click();
  await expect(second).toHaveAttribute('aria-selected', 'true');
  await third.focus();
  await page.keyboard.press('Enter');
  await expect(third).toHaveAttribute('aria-selected', 'true');
});
