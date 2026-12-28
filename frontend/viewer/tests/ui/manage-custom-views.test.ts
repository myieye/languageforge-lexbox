import {expect, test, type Locator, type Page} from '@playwright/test';
import {DemoProjectPage} from './demo-project.page';
import {ViewBase} from '$lib/dotnet-types/generated-types/MiniLcm/Models/ViewBase';
import {UserProjectRole} from '$lib/dotnet-types/generated-types/LcmCrdt/UserProjectRole';

/** Drags a finger down from just below the top of `locator` (CDP, so chromium only) */
async function swipeDown(page: Page, locator: Locator) {
  const box = (await locator.boundingBox())!;
  const x = box.x + box.width / 2;
  const y = box.y + 20;
  const cdp = await page.context().newCDPSession(page);
  await cdp.send('Input.dispatchTouchEvent', {type: 'touchStart', touchPoints: [{x, y}]});
  for (let dy = 20; dy <= 300; dy += 20) {
    await cdp.send('Input.dispatchTouchEvent', {type: 'touchMove', touchPoints: [{x, y: y + dy}]});
    await page.waitForTimeout(16);
  }
  await cdp.send('Input.dispatchTouchEvent', {type: 'touchEnd', touchPoints: []});
}

test.describe('Manage Custom Views on mobile', () => {
  test.use({hasTouch: true, viewport: {width: 390, height: 844}});

  test('opens again after being swiped closed', async ({page, browserName}) => {
    test.skip(browserName !== 'chromium', 'CDP touch events');
    const projectPage = new DemoProjectPage(page);
    await projectPage.goto();
    await page.evaluate((role) => window.__PLAYWRIGHT_UTILS__.setProjectRole(role), UserProjectRole.Manager);
    const viewsButton = page.getByRole('button').filter({has: page.locator('.i-mdi-layers')});
    const manageButton = page.getByRole('button', {name: 'Manage custom views'});
    const manage = page.getByRole('dialog', {name: 'Manage Custom Views'});
    async function openManage() {
      // The first tap after a swipe is sometimes ignored
      await expect(async () => {
        await viewsButton.tap();
        await expect(manageButton).toBeVisible({timeout: 1000});
      }).toPass();
      await page.waitForTimeout(500); // drawer slide-in
      await manageButton.tap();
      await expect(manage).toBeVisible();
    }

    await openManage();
    await page.waitForTimeout(500); // drawer slide-in
    await swipeDown(page, manage);
    await expect(manage).toHaveCount(0);

    await openManage();
  });
});

test('editing a view keeps fields only a newer app version knows', async ({page}) => {
  await new DemoProjectPage(page).goto();
  const id = await page.evaluate(async ({base, role}) => {
    const {addCustomView, setProjectRole} = window.__PLAYWRIGHT_UTILS__;
    setProjectRole(role);
    const created = await addCustomView({
      id: crypto.randomUUID(), name: 'Newer view', base,
      entryFields: [{fieldId: 'lexemeForm'}, {fieldId: 'fromTheFuture'}], senseFields: [], exampleFields: [],
    });
    return created.id;
  }, {base: ViewBase.FwLite, role: UserProjectRole.Manager});

  await page.getByRole('button').filter({has: page.locator('.i-mdi-layers')}).first().click();
  await page.getByRole('button', {name: 'Manage custom views'}).click();
  await page.getByRole('button', {name: 'Edit Newer view'}).click();
  const edit = page.getByRole('dialog', {name: 'Edit Custom View'});
  await edit.getByRole('checkbox', {name: 'Note'}).click();
  await edit.getByRole('checkbox', {name: 'Display as'}).click();
  await edit.getByRole('checkbox', {name: 'Note'}).click();
  await edit.getByRole('button', {name: 'Save View'}).click();
  await expect(edit).toBeHidden();

  const saved = await page.evaluate(id => window.__PLAYWRIGHT_UTILS__.demoApi.getCustomView(id), id);
  expect(saved?.entryFields.map(f => f.fieldId)).toEqual(['lexemeForm', 'fromTheFuture', 'citationForm']);
});
