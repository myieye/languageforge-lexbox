import {expect, test, type Page} from '@playwright/test';
import {DemoProjectPage} from './demo-project.page';
import {ViewBase} from '$lib/dotnet-types/generated-types/MiniLcm/Models/ViewBase';
import {UserProjectRole} from '$lib/dotnet-types/generated-types/LcmCrdt/UserProjectRole';

// The demo's only custom view. It shows neither notes nor definitions
const CUSTOM = {id: 'a1b2c3d4-e5f6-7890-abcd-ef1234567890', name: 'Portuguese and audio'};

function setRole(page: Page, role: UserProjectRole) {
  return page.evaluate((role) => window.__PLAYWRIGHT_UTILS__.setProjectRole(role), role);
}

/** What the manager's change looks like on another device: it is there, but nobody told the screen */
async function openWithDefault(page: Page, viewId: string): Promise<DemoProjectPage> {
  await page.addInitScript((id) => {
    if (!sessionStorage.getItem('demo-default-view')) sessionStorage.setItem('demo-default-view', id);
  }, viewId);
  const projectPage = new DemoProjectPage(page);
  await projectPage.goto();
  return projectPage;
}

async function openPicker(page: Page) {
  await page.locator('button:has(.i-mdi-layers)').first().click();
  await expect(page.getByRole('radio', {name: 'FieldWorks Lite'})).toBeVisible();
}

const newWord = (page: Page) => page.getByRole('button', {name: 'New Word'});
const newEntry = (page: Page) => page.getByRole('button', {name: 'New Entry'});

test('a manager sets the default, and everyone gets it at the next opening', async ({page}) => {
  const projectPage = new DemoProjectPage(page);
  await projectPage.goto();
  await setRole(page, UserProjectRole.Manager);
  await openPicker(page);
  await expect(page.getByText('Project default')).toHaveCount(0);
  await page.getByRole('button', {name: 'Manage views'}).click();
  const manage = page.getByRole('dialog', {name: 'Manage Views'});
  const select = manage.getByRole('button', {name: 'Default view'});
  await expect(select).toHaveText('Not set');
  await expect(manage).toContainText('People see FieldWorks Lite until they choose another view');
  await select.click();
  await page.getByRole('option', {name: 'FieldWorks Classic'}).click();
  await expect(select).toHaveText('FieldWorks Classic');
  await expect(manage).toContainText('People see FieldWorks Classic until they choose another view');
  await expect(manage.getByRole('status').filter({hasText: 'Default view changed'})).toBeVisible();
  await page.keyboard.press('Escape');
  // Not under the manager's hands
  await expect(newWord(page)).toBeVisible();

  await projectPage.goto();
  await expect(newEntry(page)).toBeVisible();
});

test('somebody chooses another view, and goes back to the project\'s', async ({page}) => {
  const projectPage = await openWithDefault(page, ViewBase.FieldWorks);
  await expect(newEntry(page)).toBeVisible();
  await openPicker(page);
  const projectDefault = page.getByRole('radio', {name: 'FieldWorks Classic · Project default'});
  await expect(projectDefault).toBeChecked();
  await page.getByRole('radio', {name: 'FieldWorks Lite'}).click();
  await expect(newWord(page)).toBeVisible();

  await projectPage.goto();
  await expect(newWord(page)).toBeVisible();
  await openPicker(page);
  await projectDefault.click();
  await expect(newEntry(page)).toBeVisible();

  // Following the project again, so the next default counts too
  await page.evaluate((id) => window.__PLAYWRIGHT_UTILS__.demoApi.setDefaultView(id), ViewBase.FwLite);
  await projectPage.goto();
  await expect(newWord(page)).toBeVisible();
});

test('only managers can change it', async ({page}) => {
  await openWithDefault(page, ViewBase.FieldWorks);
  await setRole(page, UserProjectRole.Editor);
  await openPicker(page);
  await expect(page.getByRole('radio', {name: 'FieldWorks Classic · Project default'})).toBeChecked();
  await expect(page.getByRole('button', {name: 'Manage views'})).toHaveCount(0);
});

test('no other view flashes, and no word can be added, until the default is known', async ({page}) => {
  await page.addInitScript(() => {
    const seen: string[] = [];
    Object.assign(window, {seen});
    new MutationObserver(() => {
      const text = document.body?.innerText ?? '';
      if (/New Word|(filter|select a|\d)\s+words?\b|Display as/i.test(text)) seen.push(text);
    }).observe(document, {subtree: true, childList: true, characterData: true});
  });
  const projectPage = await openWithDefault(page, ViewBase.FieldWorks);
  const [entry] = await page.evaluate(() => window.__PLAYWRIGHT_UTILS__.demoApi.getEntries({offset: 0, count: 1} as never));
  await page.evaluate(() => sessionStorage.setItem('demo-default-view-held', 'true'));
  await page.goto(`/testing/project-view/browse?entryId=${entry.id}&entryOpen=true`);
  await expect(page.getByRole('textbox', {name: 'Filter'})).toBeVisible();
  await expect(projectPage.entriesList.skeletons.first()).toBeVisible();
  await page.waitForTimeout(1000); // everything but the default has arrived
  await expect(newWord(page).or(newEntry(page))).toHaveCount(0);
  await expect(projectPage.entriesList.entryRows.filter({hasText: /\S/})).toHaveCount(0);
  await expect(page.locator('[data-field-id]')).toHaveCount(0);
  await page.keyboard.press('Control+e');
  await expect(page.getByRole('dialog')).toHaveCount(0);

  await page.evaluate(() => sessionStorage.removeItem('demo-default-view-held'));
  await expect(newEntry(page)).toBeVisible();
  await expect(page.locator('[data-field-id="literalMeaning"]')).toBeVisible();
  await expect.poll(() => projectPage.entriesList.entryRows.filter({hasText: /\S/}).count()).toBeGreaterThan(3);
  expect(await page.evaluate(() => (window as unknown as {seen: string[]}).seen)).toEqual([]);
});

test('a link to the tasks still opens them when the default takes a while', async ({page}) => {
  await openWithDefault(page, ViewBase.FieldWorks);
  await page.evaluate(() => sessionStorage.setItem('demo-default-view-held', 'true'));
  await page.goto('/testing/project-view/tasks');
  await expect(page.getByRole('button', {name: 'Tasks'})).toBeVisible();
  await page.waitForTimeout(1000); // everything but the default has arrived
  await page.evaluate(() => sessionStorage.removeItem('demo-default-view-held'));
  await expect(page.getByRole('heading', {name: 'Tasks', level: 1})).toBeVisible();
  expect(page.url()).toContain('/tasks');
});

test('choosing the shown view again follows the project, or keeps the view when the default has changed', async ({page}) => {
  const projectPage = await openWithDefault(page, ViewBase.FwLite);
  const setDefault = (viewId: string) => page.evaluate((id) => window.__PLAYWRIGHT_UTILS__.demoApi.setDefaultView(id), viewId);
  const classic = page.getByRole('radio', {name: 'FieldWorks Classic'});
  await openPicker(page);
  await classic.click();
  await setDefault(ViewBase.FieldWorks);
  await projectPage.goto();
  await openPicker(page);
  await expect(classic).toBeChecked();
  await classic.click(); // their own choice until now
  await setDefault(CUSTOM.id);
  await projectPage.goto();
  await openPicker(page);
  await expect(page.getByRole('radio', {name: CUSTOM.name})).toBeChecked();

  await setDefault(ViewBase.FieldWorks);
  await page.getByRole('radio', {name: CUSTOM.name}).click();
  await projectPage.goto();
  await openPicker(page);
  await expect(page.getByRole('radio', {name: CUSTOM.name})).toBeChecked();
});

test('a default that arrives while somebody types takes nothing away', async ({page}) => {
  const projectPage = new DemoProjectPage(page);
  await projectPage.goto();
  await projectPage.entriesList.entryRows.first().click();
  const note = page.locator('[data-field-id="note"] [contenteditable]').first();
  await note.click();
  await page.keyboard.type('half a sentence');
  await page.evaluate((id) => window.__PLAYWRIGHT_UTILS__.demoApi.setDefaultView(id), CUSTOM.id);
  // Opening the picker reads the newest default
  await openPicker(page);
  await expect(page.getByRole('radio', {name: new RegExp(`${CUSTOM.name}.*Project default`)})).not.toBeChecked();
  await page.keyboard.press('Escape');
  await expect(note).toContainText('half a sentence');
});

test('a new word has the fields of the default view', async ({page}) => {
  await openWithDefault(page, CUSTOM.id);
  await newWord(page).first().click();
  const dialog = page.getByRole('dialog', {name: 'New Word'});
  await expect(dialog.locator('[data-field-id="gloss"]')).toBeVisible();
  await expect(dialog.locator('[data-field-id="definition"]')).toBeHidden();
});

test('deleting another view than the default doesn\'t mention the default', async ({page}) => {
  await openWithDefault(page, ViewBase.FieldWorks);
  await setRole(page, UserProjectRole.Manager);
  await openPicker(page);
  await page.getByRole('button', {name: 'Manage views'}).click();
  await page.getByRole('button', {name: `Delete ${CUSTOM.name}`}).click();
  const confirm = page.getByRole('alertdialog');
  await expect(confirm).toContainText(CUSTOM.name);
  await expect(confirm).not.toContainText('default');
});

test.describe('on a phone', () => {
  test.use({viewport: {width: 320, height: 640}, hasTouch: true});

  test('the default view fits, and deleting it says what people get', async ({page}) => {
    await openWithDefault(page, CUSTOM.id);
    await setRole(page, UserProjectRole.Manager);
    await openPicker(page);
    await expect(page.getByText('Project default')).toBeInViewport();
    await page.getByRole('button', {name: 'Manage views'}).click();
    const manage = page.getByRole('dialog', {name: 'Manage Views'});
    await expect(manage.getByRole('button', {name: 'Default view'})).toHaveText(CUSTOM.name);
    expect(await manage.evaluate((el) => el.scrollWidth - el.clientWidth)).toBeLessThanOrEqual(0);

    await manage.getByRole('button', {name: 'Default view'}).click();
    await page.getByRole('option', {name: 'FieldWorks Classic'}).click();
    await manage.getByRole('button', {name: 'Default view'}).click();
    await page.getByRole('option', {name: CUSTOM.name}).click();
    const changed = manage.getByText('Default view changed');
    await expect(changed).toBeVisible();

    await manage.getByRole('button', {name: `Delete ${CUSTOM.name}`}).click();
    const confirm = page.getByRole('alertdialog');
    await expect(confirm).toContainText('This is the default view. People who haven\'t chosen a view will see FieldWorks Lite.');
    await confirm.getByRole('button', {name: /Delete/}).click();
    await expect(manage.getByRole('button', {name: 'Default view'})).toHaveText('View not available');
    await expect(changed).toHaveCount(0);
    // Lite must be possible to choose, also while people see it because the default is gone
    await manage.getByRole('button', {name: 'Default view'}).click();
    await page.getByRole('option', {name: 'FieldWorks Lite'}).click();
    await expect(manage.getByRole('button', {name: 'Default view'})).toHaveText('FieldWorks Lite');
  });
});
