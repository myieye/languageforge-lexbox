import {expect, test, type Page} from '@playwright/test';
import {DemoProjectPage} from './demo-project.page';
import {UserProjectRole} from '$lib/dotnet-types/generated-types/LcmCrdt/UserProjectRole';
import {ViewBase} from '$lib/dotnet-types/generated-types/MiniLcm/Models/ViewBase';

test.use({hasTouch: true, viewport: {width: 390, height: 844}});

async function openManage(page: Page) {
  await new DemoProjectPage(page).goto();
  await page.evaluate(({role, base}) => {
    window.__PLAYWRIGHT_UTILS__.setProjectRole(role);
    return window.__PLAYWRIGHT_UTILS__.addCustomView({
      id: crypto.randomUUID(), name: 'My words', base,
      entryFields: [{fieldId: 'lexemeForm'}], senseFields: [{fieldId: 'gloss'}], exampleFields: [],
    });
  }, {role: UserProjectRole.Manager, base: ViewBase.FwLite});
  await page.getByRole('button').filter({has: page.locator('.i-mdi-layers')}).tap();
  await page.getByRole('button', {name: 'Manage custom views'}).tap();
  const manage = page.getByRole('dialog', {name: 'Manage Custom Views'});
  await expect(manage).toBeVisible();
  await page.waitForTimeout(600); // drawer slide-in
  return manage;
}

/** Waits until the layer has its own history entry, or Back would take the one below it */
async function goBack(page: Page, key: string) {
  await expect.poll(() => page.evaluate(() => (history.state as {key?: string} | null)?.key)).toBe(key);
  await page.waitForTimeout(100);
  await page.goBack();
}

test('Back asks before it throws away changes to a view', async ({page}) => {
  const manage = await openManage(page);
  const url = page.url();
  await manage.getByRole('button', {name: 'Edit My words'}).tap();
  const edit = page.getByRole('dialog', {name: 'Edit Custom View'});
  await edit.getByRole('textbox').fill('Our words');

  const ask = page.getByRole('alertdialog', {name: 'Leave without saving?'});
  await goBack(page, 'edit-custom-view-dialog');
  await expect(ask).toBeVisible();
  await ask.getByRole('button', {name: 'Keep editing'}).tap();
  await expect(ask).toHaveCount(0);
  await expect(edit.getByRole('textbox')).toHaveValue('Our words');

  // Back also answers the question, and staying doesn't use the question up
  await goBack(page, 'edit-custom-view-dialog');
  await expect(ask).toBeVisible();
  await goBack(page, 'leave-custom-view-dialog');
  await expect(ask).toHaveCount(0);
  await expect(edit.getByRole('textbox')).toHaveValue('Our words');

  await goBack(page, 'edit-custom-view-dialog');
  await ask.getByRole('button', {name: 'Leave'}).tap();
  await expect(edit).toHaveCount(0);
  await expect(manage).toBeVisible();
  await expect(manage.getByText('My words', {exact: true})).toBeVisible();
  await expect(page).toHaveURL(url);
});

test('the close button of a new view asks too', async ({page}) => {
  const manage = await openManage(page);
  await manage.getByRole('button', {name: 'New Custom View'}).tap();
  const create = page.getByRole('dialog', {name: 'Create Custom View'});
  await create.getByRole('checkbox', {name: 'Note'}).first().tap();
  await create.getByRole('button', {name: 'Close'}).tap();
  const ask = page.getByRole('alertdialog', {name: 'Leave without saving?'});
  await expect(ask).toBeVisible();
  await ask.getByRole('button', {name: 'Keep editing'}).tap();
  await expect(ask).toHaveCount(0);
  await expect(create.getByRole('checkbox', {name: 'Note'}).first()).not.toBeChecked();
  await create.getByRole('button', {name: 'Cancel'}).tap();
  await expect(ask).toHaveCount(0);
  await expect(manage).toBeVisible();
});

test('Back leaves a view without changes, or a saved one, without asking', async ({page}) => {
  const manage = await openManage(page);
  await manage.getByRole('button', {name: 'New Custom View'}).tap();
  const create = page.getByRole('dialog', {name: 'Create Custom View'});
  await expect(create).toBeVisible();
  await goBack(page, 'create-custom-view-dialog');
  await expect(create).toHaveCount(0);
  await expect(manage).toBeVisible();
  await page.waitForTimeout(600); // drawer slide-in

  await manage.getByRole('button', {name: 'Edit My words'}).tap();
  const edit = page.getByRole('dialog', {name: 'Edit Custom View'});
  await expect(edit).toBeVisible();
  await goBack(page, 'edit-custom-view-dialog');
  await expect(edit).toHaveCount(0);
  await expect(manage).toBeVisible();
  await page.waitForTimeout(600); // drawer slide-in

  await manage.getByRole('button', {name: 'New Custom View'}).tap();
  await create.getByRole('textbox').fill('For children');
  await create.getByRole('button', {name: 'Create View'}).tap();
  await expect(create).toHaveCount(0);
  await expect(page.getByRole('alertdialog')).toHaveCount(0);
  await expect(manage.getByText('For children')).toBeVisible();
  await page.waitForTimeout(600); // drawer slide-in
  await page.goBack();
  await expect(manage).toHaveCount(0);
});
