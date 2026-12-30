import {expect, test, type Locator, type Page} from '@playwright/test';
import {ViewBase} from '$lib/dotnet-types/generated-types/MiniLcm/Models/ViewBase';
import type {ICustomView} from '$lib/dotnet-types/generated-types/MiniLcm/Models/ICustomView';
import {DemoProjectPage} from './demo-project.page';

async function useView(page: Page, view: string): Promise<void> {
  await page.locator('button:has(.i-mdi-layers)').first().click();
  await page.getByRole('radio', {name: view}).click();
  await page.keyboard.press('Escape');
}

type ViewFields = {entry: string[]; sense?: string[]; example?: string[]} & Pick<Partial<ICustomView>, 'vernacular' | 'base' | 'name'>;

function customView({entry, sense = [], example = [], ...rest}: ViewFields): ICustomView {
  const [entryFields, senseFields, exampleFields] = [entry, sense, example].map(ids => ids.map(fieldId => ({fieldId})));
  return {id: crypto.randomUUID(), name: 'Test view', base: ViewBase.FwLite, entryFields, senseFields, exampleFields, ...rest};
}

async function useCustomView(page: Page, fields: ViewFields): Promise<ICustomView> {
  const view = customView(fields);
  await page.evaluate(view => window.__PLAYWRIGHT_UTILS__.addCustomView(view), view);
  await useView(page, view.name);
  return view;
}

async function createdSenses(page: Page, headword: string) {
  return page.evaluate(async headword => {
    const entries = await window.__PLAYWRIGHT_UTILS__.demoApi.getEntries(undefined);
    return entries.filter(e => [e.lexemeForm.seh, e.citationForm.seh].includes(headword)).map(e => e.senses);
  }, headword);
}

/** The row under the search results that offers to add the searched word */
async function addSearchedWord(projectPage: DemoProjectPage, search: string): Promise<Locator> {
  await projectPage.entriesList.filterByText(search);
  await projectPage.page.getByText('Add to dictionary').first().click();
  const dialog = projectPage.page.getByRole('dialog');
  await expect(dialog).toBeVisible();
  return dialog;
}

async function openNewEntryDialog(page: Page): Promise<Locator> {
  await page.getByRole('button', {name: /new (entry|word)/i}).first().click();
  const dialog = page.getByRole('dialog');
  await expect(dialog).toBeVisible();
  return dialog;
}

async function shownFields(dialog: Locator): Promise<(string | null)[]> {
  return dialog.locator('[data-field-id]:visible').evaluateAll(fields => fields.map(f => f.getAttribute('data-field-id')));
}

test.describe('New entry fields', () => {
  test('the built-in views show the short set of fields', async ({page}) => {
    await new DemoProjectPage(page).goto();
    const dialog = await openNewEntryDialog(page);
    await expect.poll(() => shownFields(dialog)).toEqual(['lexemeForm', 'gloss', 'definition', 'partOfSpeechId']);
    await page.keyboard.press('Escape');

    await useView(page, 'FieldWorks Classic');
    await openNewEntryDialog(page);
    await expect.poll(() => shownFields(dialog)).toEqual(['lexemeForm', 'morphType', 'gloss', 'definition', 'partOfSpeechId']);
  });

  test('a custom view hides its hidden fields', async ({page}) => {
    await new DemoProjectPage(page).goto();
    await useCustomView(page, {entry: ['lexemeForm', 'note'], sense: ['gloss', 'semanticDomains']});
    const dialog = await openNewEntryDialog(page);
    await expect.poll(() => shownFields(dialog)).toEqual(['lexemeForm', 'gloss']);
  });

  test('an unfinished word keeps the fields it was typed in', async ({page}) => {
    await new DemoProjectPage(page).goto();
    await useCustomView(page, {entry: ['lexemeForm', 'citationForm'], sense: ['gloss'], name: 'With Display as'});
    const dialog = await openNewEntryDialog(page);
    await dialog.locator('[data-field-id="citationForm"] input').first().fill('typed-citation');
    await page.keyboard.press('Escape');
    await expect(dialog).toBeHidden();

    await useCustomView(page, {entry: ['lexemeForm'], sense: ['gloss']});
    await openNewEntryDialog(page);
    await expect(dialog.locator('[data-field-id="citationForm"] input').first()).toHaveValue('typed-citation');
    await dialog.getByRole('button', {name: 'Start new'}).click();
    await expect.poll(() => shownFields(dialog)).toEqual(['lexemeForm', 'gloss']);
  });

  test('the morph type follows the view, not its base', async ({page}) => {
    await new DemoProjectPage(page).goto();
    await useCustomView(page, {entry: ['lexemeForm', 'morphType'], base: ViewBase.FwLite, name: 'Lite with morph type'});
    const dialog = await openNewEntryDialog(page);
    await expect.poll(() => shownFields(dialog)).toEqual(['lexemeForm', 'morphType']);
    await page.keyboard.press('Escape');

    await useCustomView(page, {entry: ['lexemeForm'], base: ViewBase.FieldWorks, name: 'Classic without morph type'});
    await openNewEntryDialog(page);
    await expect.poll(() => shownFields(dialog)).toEqual(['lexemeForm']);
    // An affix needs it, so it shows after all
    await dialog.getByRole('textbox').first().fill('-zed');
    await expect.poll(() => shownFields(dialog)).toEqual(['lexemeForm', 'morphType']);
  });

  test('a view that hides the word picks the morph type from the markers in the field it does show', async ({page}) => {
    await new DemoProjectPage(page).goto();
    await useCustomView(page, {entry: ['citationForm']});
    const dialog = await openNewEntryDialog(page);
    await dialog.getByRole('textbox').first().fill('-zedcite');
    await expect.poll(() => shownFields(dialog)).toEqual(['morphType', 'citationForm']);
    const picker = dialog.locator('[data-field-id="morphType"]').getByRole('combobox');
    await expect(picker).toHaveText('suffix');

    // Nothing rewrites the markers in Display as, so they must not undo a pick
    await picker.click();
    await page.getByRole('option', {name: 'enclitic', exact: true}).click();
    await expect(picker).toHaveText('enclitic');
    await dialog.getByRole('button', {name: 'Add word'}).click();
    await expect(dialog).toBeHidden();
    const created = await page.evaluate(async () => (await window.__PLAYWRIGHT_UTILS__.demoApi.getEntries(undefined))
      .filter(e => Object.values(e.citationForm).includes('-zedcite')).map(e => e.morphType));
    expect(created).toEqual(['Enclitic']);
  });

  test('a view without meaning fields creates a word without an empty meaning', async ({page}) => {
    await new DemoProjectPage(page).goto();
    await useCustomView(page, {entry: ['lexemeForm']});
    const dialog = await openNewEntryDialog(page);
    await expect.poll(() => shownFields(dialog)).toEqual(['lexemeForm']);
    await expect(dialog.getByText('Meaning', {exact: true})).toHaveCount(0);
    await dialog.getByRole('textbox').first().fill('zedword');
    await dialog.getByRole('button', {name: 'Add word'}).click();
    await expect(dialog).toBeHidden();
    expect(await createdSenses(page, 'zedword')).toEqual([[]]);
  });

  test('a view that hides the word asks for the field it does show', async ({page}) => {
    await new DemoProjectPage(page).goto();
    await useCustomView(page, {entry: ['citationForm'], sense: ['gloss']});
    const dialog = await openNewEntryDialog(page);
    await expect(dialog.locator('[data-field-id="citationForm"] input').first()).toBeFocused();
    await dialog.getByRole('button', {name: 'Add word'}).click();
    await expect(dialog.getByText('Display as is required', {exact: true})).toBeVisible();
    await dialog.locator('[data-field-id="citationForm"] input').first().fill('zedcite');
    await dialog.getByRole('button', {name: 'Add word'}).click();
    await expect(dialog).toBeHidden();
    expect(await createdSenses(page, 'zedcite')).toHaveLength(1);
  });

  test('searched text shows even if the view hides its field and language', async ({page}) => {
    const projectPage = new DemoProjectPage(page);
    await projectPage.goto();
    await useCustomView(page, {entry: ['citationForm'], sense: ['gloss'], vernacular: [{wsId: 'seh-Zxxx-x-audio'}]});
    const dialog = await addSearchedWord(projectPage, 'zedsearch');
    await expect.poll(() => shownFields(dialog)).toEqual(['lexemeForm', 'citationForm', 'gloss']);
    await expect(dialog.locator('[data-field-id="lexemeForm"] input')).toHaveValue('zedsearch');
    // Only the field with the text gets the extra language
    await expect(dialog.locator('[data-field-id="citationForm"] input')).toHaveCount(0);
  });

  test('a filtered part of speech shows even if the view hides it', async ({page}) => {
    const projectPage = new DemoProjectPage(page);
    await projectPage.goto();
    await useCustomView(page, {entry: ['lexemeForm'], sense: ['gloss']});
    await page.getByRole('button', {name: 'Toggle filters'}).click();
    await page.getByRole('combobox').filter({hasText: 'Any part of speech'}).click();
    await page.getByRole('option', {name: 'Noun', exact: true}).click();
    await page.keyboard.press('Escape');
    const dialog = await openNewEntryDialog(page);
    await expect.poll(() => shownFields(dialog)).toEqual(['lexemeForm', 'gloss', 'partOfSpeechId']);
    await expect(dialog.getByText('From active filter')).toBeVisible();
  });

  test('keeps showing what was typed when the view changes', async ({page}) => {
    await new DemoProjectPage(page).goto();
    const view = await useCustomView(page, {entry: ['lexemeForm'], sense: ['gloss', 'definition']});
    const dialog = await openNewEntryDialog(page);
    const gloss = dialog.locator('[data-field-id="gloss"] input').first();
    await gloss.fill('typed');
    await page.evaluate(view => window.__PLAYWRIGHT_UTILS__.updateCustomView(view),
      {...view, senseFields: [{fieldId: 'definition'}], analysis: [{wsId: 'seh-Zxxx-x-audio'}]});
    await expect(page.locator('[data-field-id="gloss"]:visible')).toHaveCount(1);
    await expect(gloss).toHaveValue('typed');
  });

  test('the duplicate check shows why a word matches, even in a hidden field', async ({page}) => {
    const projectPage = new DemoProjectPage(page);
    await projectPage.goto();
    const {id: entryId} = await projectPage.api.createEntryWithForms({seh: 'zeddupe'});
    await page.evaluate(entryId => window.__PLAYWRIGHT_UTILS__.demoApi.createSense(entryId, {
      id: crypto.randomUUID(), entryId, gloss: {en: 'hidden gloss'}, definition: {}, semanticDomains: [], exampleSentences: [], pictures: [],
    }), entryId);
    await useCustomView(page, {entry: ['lexemeForm']});
    const dialog = await openNewEntryDialog(page);
    await dialog.getByRole('textbox').first().fill('zeddupe');
    await dialog.getByText(/already exist/i).first().click();
    await expect(dialog.getByText('hidden gloss')).toBeVisible();
  });

  test('keeps the buttons in reach on a small window', async ({page}) => {
    await new DemoProjectPage(page).goto();
    const dialog = await openNewEntryDialog(page);
    const create = dialog.getByRole('button', {name: 'Add word'});
    for (const size of [{width: 1000, height: 500}, {width: 390, height: 600}]) {
      await page.setViewportSize(size);
      await expect(create).toBeInViewport({ratio: 1});
    }
    await create.click();
    await expect(dialog.getByText('Word or Display as is required')).toBeInViewport({ratio: 1});
  });
});
