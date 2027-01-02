import {expect, test} from '@playwright/test';
import {DemoProjectPage} from './demo-project.page';

const definition = 'a long text about how the word is used '.repeat(256);

test('a long definition leaves room for other words in the list', async ({page}) => {
  const projectPage = new DemoProjectPage(page);
  await projectPage.goto();
  await page.evaluate(async (text) => {
    const {demoApi} = window.__PLAYWRIGHT_UTILS__;
    const [first] = await demoApi.getEntries({offset: 0, count: 1} as never);
    for (const [form, long] of [['qlongword1', text], ['qlongword2', 'short']]) {
      await demoApi.createEntry({
        ...first, id: crypto.randomUUID(), lexemeForm: {seh: form}, citationForm: {}, components: [], complexForms: [],
        senses: [{
          ...first.senses[0], id: crypto.randomUUID(), gloss: {}, exampleSentences: [], semanticDomains: [],
          definition: {en: {spans: [{text: long, ws: 'en'}]}},
        }],
      }, {autoAddMainPublication: false} as never);
    }
  }, definition);
  await projectPage.entriesList.filterByText('qlongword');
  const long = projectPage.entriesList.entryRows.filter({hasText: 'qlongword1'});
  const short = projectPage.entriesList.entryRows.filter({hasText: 'qlongword2'});

  await expect(short).toBeInViewport({ratio: 1});
  expect((await long.boundingBox())!.height).toBeLessThan(150);
  // A short one is as high as before
  const shortHeight = (await short.boundingBox())!.height;
  expect(shortHeight).toBeLessThan(90);
  await expect(long).toContainText('a long text about');

  await page.locator('button:has(.i-mdi-layers)').first().click();
  await page.getByRole('tab', {name: 'Preview'}).click();
  await page.keyboard.press('Escape');
  await expect(long.locator('strong')).toBeVisible();
  await expect(short).toBeInViewport({ratio: 1});
  expect((await long.boundingBox())!.height).toBeLessThan(200);
});

test('a match in the part of a long definition that is cut off gets its own line', async ({page}) => {
  const projectPage = new DemoProjectPage(page);
  await projectPage.goto();
  await page.evaluate(async (text) => {
    const {demoApi} = window.__PLAYWRIGHT_UTILS__;
    const [first] = await demoApi.getEntries({offset: 0, count: 1} as never);
    await demoApi.createEntry({
      ...first, id: crypto.randomUUID(), lexemeForm: {seh: 'qlongword'}, citationForm: {}, components: [], complexForms: [],
      senses: [{
        ...first.senses[0], id: crypto.randomUUID(), gloss: {}, exampleSentences: [], semanticDomains: [],
        definition: {en: {spans: [{text: `qstart ${text} qzebra`, ws: 'en'}]}},
      }],
    }, {autoAddMainPublication: false} as never);
  }, definition);
  const row = projectPage.entriesList.entryRows.filter({hasText: 'qlongword'}).first();
  await projectPage.entriesList.filterByText('qzebra');
  // Results from definitions are listed on request
  await page.getByRole('button', {name: /definitions/}).click();
  await expect(row.getByTestId('match-line')).toContainText('qzebra');
  await projectPage.entriesList.filterByText('qstart');
  await expect(row).toBeVisible();
  await expect(row.getByTestId('match-line')).toHaveCount(0);
});

test('a long definition leaves room for the other meanings when picking one', async ({page}) => {
  const projectPage = new DemoProjectPage(page);
  await projectPage.goto();
  await page.evaluate(async (text) => {
    const {demoApi} = window.__PLAYWRIGHT_UTILS__;
    const [first] = await demoApi.getEntries({offset: 0, count: 1} as never);
    await demoApi.createEntry({
      ...first, id: crypto.randomUUID(), lexemeForm: {seh: 'qlongword'}, citationForm: {}, components: [], complexForms: [],
      senses: [text, 'short'].map((definition, i) => ({
        ...first.senses[0], id: crypto.randomUUID(), gloss: {en: `gloss${i + 1}`}, exampleSentences: [], semanticDomains: [],
        definition: {en: {spans: [{text: definition, ws: 'en'}]}},
      })),
    }, {autoAddMainPublication: false} as never);
  }, definition);
  await projectPage.entriesList.selectEntryByIndex(0);
  await projectPage.entryView.waitForEntryLoaded();
  await page.locator('[data-field-id="components"]').getByRole('button').last().click();
  const dialog = page.getByRole('dialog');
  await dialog.getByRole('textbox').fill('qlongword');
  await dialog.getByRole('row').filter({hasText: 'qlongword'}).first().click();

  const long = dialog.locator('[data-slot=dialog-footer]').getByRole('row').filter({hasText: 'gloss1'});
  await expect(long).toContainText('a long text about');
  expect((await long.boundingBox())!.height).toBeLessThan(150);
});
