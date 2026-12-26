import {expect, test} from '@playwright/test';
import {ViewBase} from '$lib/dotnet-types/generated-types/MiniLcm/Models/ViewBase';
import {DemoProjectPage} from './demo-project.page';

// An entry with every field the word list and the preview can show, and a view that shows only its word and definition.
async function setup(projectPage: DemoProjectPage): Promise<string> {
  const {page} = projectPage;
  await projectPage.goto();
  const {id: entryId} = await projectPage.api.createEntryWithForms({seh: '0000'});
  await page.evaluate(async ({entryId, base}) => {
    const {demoApi: api, addCustomView} = window.__PLAYWRIGHT_UTILS__;
    const noun = (await api.getPartsOfSpeech()).find(pos => pos.name.en === 'Noun')!;
    const senseId = crypto.randomUUID();
    await api.createSense(entryId, {
      id: senseId, entryId, gloss: {en: 'my gloss'}, definition: {en: {spans: [{text: 'my definition', ws: 'en'}]}},
      partOfSpeech: noun, partOfSpeechId: noun.id, semanticDomains: [], exampleSentences: [], pictures: [],
    });
    await api.createExampleSentence(entryId, senseId, {
      id: crypto.randomUUID(), senseId, translations: [], reference: {spans: []}, sentence: {ny: {spans: [{text: 'my sentence', ws: 'ny'}]}},
    });
    await addCustomView({
      id: crypto.randomUUID(), name: 'Test view', base,
      entryFields: [{fieldId: 'lexemeForm'}], senseFields: [{fieldId: 'definition'}], exampleFields: [],
    });
  }, {entryId, base: ViewBase.FwLite});
  await page.locator('button:has(.i-mdi-layers)').first().click();
  await page.getByRole('radio', {name: 'Test view'}).click();
  return entryId;
}

test('the word list and preview leave out fields the view hides', async ({page}) => {
  const projectPage = new DemoProjectPage(page);
  await setup(projectPage);
  const row = projectPage.entriesList.entryRows.filter({hasText: '0000'});

  await expect(row).toContainText('my definition');
  await expect(row).not.toContainText('Noun');

  await page.getByRole('tab', {name: 'Preview'}).click();
  await expect(row).toContainText('my definition');
  await expect(row).not.toContainText(/Noun|my gloss|my sentence/);
});

test('the preview leaves out a meaning when the view hides everything in it', async ({page}) => {
  const projectPage = new DemoProjectPage(page);
  const entryId = await setup(projectPage);
  await page.evaluate(async (entryId) => {
    const {demoApi: api} = window.__PLAYWRIGHT_UTILS__;
    const sense = {entryId, definition: {}, semanticDomains: [], exampleSentences: [], pictures: []};
    await api.createSense(entryId, {...sense, id: crypto.randomUUID(), gloss: {en: 'only a gloss'}});
    await api.createSense(entryId, {...sense, id: crypto.randomUUID(), gloss: {}, definition: {en: {spans: [{text: 'third', ws: 'en'}]}}});
    await api.createSense(entryId, {...sense, id: crypto.randomUUID(), gloss: {}});
  }, entryId);
  const row = projectPage.entriesList.entryRows.filter({hasText: '0000'});
  await page.getByRole('tab', {name: 'Preview'}).click();

  // The others keep their numbers, and a meaning that is really empty still shows
  await expect(row).toHaveText(/1\s+·.*my definition.*3\s+·.*third.*4\s+·\s*$/s);
  await expect(row).not.toContainText(/2\s+·/);

  await page.getByRole('radio', {name: 'FieldWorks Lite'}).click();
  await expect(row).toContainText(/2\s+·.*only a gloss/s);
});

test('a task still shows the text it asks about when the view hides it', async ({page}) => {
  const projectPage = new DemoProjectPage(page);
  await setup(projectPage);
  await page.keyboard.press('Escape');
  await page.getByRole('button', {name: 'Tasks'}).first().click();
  await page.locator('[data-field-key="example-sentence:translations"]').click();
  await page.locator('[data-task-id="example-translation-pt"]').click();
  await projectPage.entriesList.entryRows.filter({hasText: '0000'}).click();

  await expect(page.getByRole('dialog').getByText('my sentence')).toBeVisible();
});

test('an open entry follows a switch to a view with other languages', async ({page}) => {
  const projectPage = new DemoProjectPage(page);
  await projectPage.goto();
  await projectPage.entriesList.entryRows.first().click();
  const words = page.locator('[data-field-id="lexemeForm"] input');
  await expect(words).toHaveCount(3);

  await page.evaluate(base => window.__PLAYWRIGHT_UTILS__.addCustomView({
    id: crypto.randomUUID(), name: 'Test view', base, vernacular: [{wsId: 'ny'}],
    entryFields: [{fieldId: 'lexemeForm'}], senseFields: [], exampleFields: [],
  }), ViewBase.FwLite);
  await page.locator('button:has(.i-mdi-layers)').first().click();
  await page.getByRole('radio', {name: 'Test view'}).click();
  await expect(words).toHaveCount(1);
});
