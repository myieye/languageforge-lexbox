import {expect, test, type Page} from '@playwright/test';
import {ViewBase} from '$lib/dotnet-types/generated-types/MiniLcm/Models/ViewBase';
import {DemoProjectPage} from './demo-project.page';

// The row of special letters in the screens and fields that other branches add

const row = (page: Page) => page.getByRole('toolbar', {name: 'Special letters'});
const letter = (page: Page, name: string) => row(page).getByRole('button', {name, exact: true});

async function start(page: Page): Promise<DemoProjectPage> {
  const project = new DemoProjectPage(page);
  await project.goto();
  await createWords(project);
  return project;
}

async function createWords(project: DemoProjectPage) {
  for (const word of ['zŋa', 'zŋu', 'zɓa', 'zɓu']) await project.api.createEntryWithForms({seh: word});
}

async function selectView(page: Page, name: string) {
  await page.locator('button:has(.i-mdi-layers)').first().click();
  await page.getByRole('radio', {name}).click();
  await page.keyboard.press('Escape');
}

test('the page for adding words: type a word with a button, then its meaning', async ({page}) => {
  await page.setViewportSize({width: 390, height: 600});
  const project = new DemoProjectPage(page);
  await project.goto();
  await page.goto('/testing/project-view/add-words');
  await page.waitForFunction(() => window.__PLAYWRIGHT_UTILS__?.demoApi);
  await createWords(project);
  await page.evaluate(() => window.__PLAYWRIGHT_UTILS__.setHasHardwareKeyboard(false));
  await page.getByRole('button', {name: 'Type a word'}).click();

  const word = page.getByLabel(/^Word /);
  await word.click();
  await word.fill('ka');
  await letter(page, 'ŋ').click();
  await expect(word).toBeFocused();
  await expect(word).toHaveValue('kaŋ');
  await word.press('Enter');
  await expect(page.getByLabel(/^Meaning /)).toBeFocused();
  await expect(row(page)).toBeHidden();
  await expect(page.getByTestId('word-card')).toContainText('kaŋ');
});

test('picking a word to merge with', async ({page}) => {
  const project = await start(page);
  await page.evaluate(() => window.__PLAYWRIGHT_UTILS__.setMerging(true));
  await project.selectEntryByFilter('zŋa');
  await page.locator('header button:has(.i-mdi-dots-vertical)').click();
  await page.getByRole('menuitem', {name: /^Merge with/}).click();
  const dialog = page.getByRole('dialog');
  const search = dialog.getByRole('textbox');
  await search.click();
  await dialog.getByRole('button', {name: 'ɓ', exact: true}).click();
  await expect(search).toHaveValue('ɓ');
  await expect(dialog.getByTestId('merge-candidate').filter({hasText: 'zɓa'})).toBeVisible();
});

test('adding an allomorph', async ({page}) => {
  const project = await start(page);
  await selectView(page, 'FieldWorks Classic');
  await page.evaluate(() => window.__PLAYWRIGHT_UTILS__.setAllomorphs([]));
  await project.selectEntryByFilter('zŋa');
  await page.locator('[data-field-id="allomorphs"]').getByRole('button', {name: 'Allomorph'}).click();
  const form = page.getByRole('dialog').getByRole('textbox').first();
  await expect(form).toBeFocused();
  await letter(page, 'ŋ').click();
  await expect(form).toHaveValue('ŋ');
});

test('a custom field in the language of the dictionary, but not one in another language', async ({page}) => {
  const project = await start(page);
  await selectView(page, 'FieldWorks Classic');
  await project.selectEntryByFilter('ambuk');
  const custom = (id: string) => page.locator(`[data-field-id="custom-${id}"]`).getByRole('textbox').first();
  const praiseName = custom('e4a9b0d2-1f4e-5b7a-8d66-0e9b7c5a4f02');
  await praiseName.click();
  await letter(page, 'ŋ').click();
  await expect(praiseName).toHaveText('ŋ');
  await expect(praiseName).toBeFocused();
  await custom('3b0c6c1e-7a1b-5f0e-9c55-2f6f1d0a9b01').click(); // region, in English
  await expect(row(page)).toBeHidden();
});

test('no buttons for a field that the view shows but does not let people edit', async ({page}) => {
  const project = await start(page);
  const field = (fieldId: string, isReadOnly: boolean) => ({fieldId, isReadOnly});
  const entryFields = [field('lexemeForm', true), field('citationForm', false)];
  await page.evaluate(({entryFields, base}) => window.__PLAYWRIGHT_UTILS__.addCustomView({
    id: crypto.randomUUID(), name: 'Partly read-only', base, entryFields, senseFields: [], exampleFields: [],
  }), {entryFields, base: ViewBase.FwLite});
  await selectView(page, 'Partly read-only');
  await project.selectEntryByFilter('zŋa');
  await page.locator('[data-field-id="citationForm"] input').first().click();
  await expect(row(page)).toBeVisible();
  await page.locator('[data-field-id="lexemeForm"] input').first().click();
  await expect(row(page)).toBeHidden();
});

test('the button for audio beside the text gets the click although the row goes away', async ({page}) => {
  const project = await start(page);
  await project.selectEntryByFilter('zŋa');
  await page.locator('[data-field-id="lexemeForm"] input').first().click();
  await expect(row(page)).toBeVisible();
  await page.locator('[data-field-id="lexemeForm"]').getByRole('button', {name: /audio|record/i}).first().click();
  await expect(page.getByRole('dialog')).toBeVisible();
  await expect(row(page)).toBeHidden();
});

test('on a phone the letter finder and the button for a new word stay above the row', async ({page}) => {
  await page.setViewportSize({width: 390, height: 600});
  await start(page);
  await page.getByRole('textbox', {name: 'Filter'}).click();
  await expect(row(page)).toBeVisible();
  const top = (await row(page).boundingBox())!.y;
  for (const name of [/^Go to letter/, /^New/]) {
    const box = (await page.getByRole('button', {name}).last().boundingBox())!;
    expect(box.y + box.height).toBeLessThanOrEqual(top);
  }
  await page.getByRole('button', {name: /^Go to letter/}).click();
  await expect(page.getByRole('toolbar', {name: 'Go to letter'})).toBeVisible();
});
