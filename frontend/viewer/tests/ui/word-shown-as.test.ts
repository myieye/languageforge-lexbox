import {expect, test, type Page} from '@playwright/test';
import {DemoProjectPage} from './demo-project.page';
import {ViewBase} from '$lib/dotnet-types/generated-types/MiniLcm/Models/ViewBase';
import {MorphTypeKind} from '$lib/dotnet-types/generated-types/MiniLcm/Models/MorphTypeKind';

/** Opens a word in a view with the given fields */
async function openWord(page: Page, options: {fields: string[], word: string, citationForm: string, morphType?: MorphTypeKind, chewa?: {word: string, citationForm: string}}) {
  const projectPage = new DemoProjectPage(page);
  await projectPage.goto();
  await page.evaluate((base) => window.__PLAYWRIGHT_UTILS__.addCustomView(base), {
    id: crypto.randomUUID(), name: 'Few fields', base: ViewBase.FwLite,
    entryFields: options.fields.map(fieldId => ({fieldId})), senseFields: [{fieldId: 'gloss'}], exampleFields: [],
  });
  await page.getByRole('button').filter({has: page.locator('.i-mdi-layers')}).click();
  await page.getByRole('radio', {name: 'Few fields'}).click();
  await page.keyboard.press('Escape');

  // Opened before it changes: this view doesn't list affixes
  const id = await projectPage.api.getEntryIdAtIndex(1);
  await projectPage.entriesList.selectEntryByIndex(1);
  await projectPage.entryView.waitForEntryLoaded();
  await page.evaluate(async ({id, word, citationForm, morphType, chewa}) => {
    const api = window.__PLAYWRIGHT_UTILS__.demoApi;
    const before = (await api.getEntry(id))!;
    await api.updateEntry(before, {
      ...before,
      lexemeForm: {seh: word, ...chewa && {ny: chewa.word}},
      citationForm: {seh: citationForm, ...chewa && {ny: chewa.citationForm}},
      morphType: morphType ?? before.morphType,
    });
  }, {id, ...options});
  const input = page.locator('[data-field-id="lexemeForm"]').getByRole('textbox').first();
  await expect(input).toHaveValue(options.word);
  return input;
}

function shownAs(page: Page) {
  return page.locator('[data-field-id="lexemeForm"]').getByText('Display as');
}

test('the word says how it is displayed when the view hides that field', async ({page}) => {
  const input = await openWord(page, {fields: ['lexemeForm'], word: 'ambuk', citationForm: 'ambuka'});
  await expect(input).toHaveAccessibleDescription('Display as: ambuka');
  await expect(input).not.toHaveAttribute('aria-invalid');

  await input.fill('ambuka');
  await expect(shownAs(page)).toHaveCount(0);
});

test('it says nothing when the view shows the field', async ({page}) => {
  await openWord(page, {fields: ['lexemeForm', 'citationForm'], word: 'ambuk', citationForm: 'ambuka'});
  await expect(page.locator('[data-field-id="citationForm"]').getByRole('textbox').first()).toHaveValue('ambuka');
  await expect(shownAs(page)).toHaveCount(0);
});

for (const citationForm of ['ambuk-', 'ambuk']) {
  test(`it says nothing for the prefix ambuk that is displayed as ${citationForm}`, async ({page}) => {
    await openWord(page, {fields: ['lexemeForm'], word: 'ambuk', citationForm, morphType: MorphTypeKind.Prefix});
    await expect(shownAs(page)).toHaveCount(0);
  });
}

test('each writing system has its own', async ({page}) => {
  await openWord(page, {fields: ['lexemeForm'], word: 'ambuk', citationForm: 'ambuk', chewa: {word: 'mbuk', citationForm: 'mbuka'}});
  await expect(shownAs(page)).toHaveText(['Display as: mbuka']);
  const chewa = page.locator('[data-field-id="lexemeForm"] [title$="(ny)"]').getByRole('textbox');
  await expect(chewa).toHaveAccessibleDescription('Display as: mbuka');
});
