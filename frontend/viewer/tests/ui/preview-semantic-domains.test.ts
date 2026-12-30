import {expect, test} from '@playwright/test';
import {ViewBase} from '$lib/dotnet-types/generated-types/MiniLcm/Models/ViewBase';
import {DemoProjectPage} from './demo-project.page';

test('the preview of the open word shows semantic domains, but lists and hidden fields do not', async ({page}) => {
  const projectPage = new DemoProjectPage(page);
  await projectPage.goto();
  const {id: entryId} = await projectPage.api.createEntryWithForms({seh: '0000'});
  await page.evaluate(async ({entryId, base}) => {
    const {demoApi: api, addCustomView} = window.__PLAYWRIGHT_UTILS__;
    const sense = {entryId, definition: {}, exampleSentences: [], pictures: []};
    const domain = {predefined: true, deletedAt: undefined, abbreviation: {}, description: {}};
    await api.createSense(entryId, {...sense, id: crypto.randomUUID(), gloss: {en: 'hen'}, semanticDomains: [
      {...domain, id: crypto.randomUUID(), code: '1.6.1.2', name: {en: 'Bird'}},
      {...domain, id: crypto.randomUUID(), code: '9', name: {}},
    ]});
    await api.createSense(entryId, {...sense, id: crypto.randomUUID(), gloss: {en: 'coward'}, semanticDomains: []});
    // A meaning with nothing else to show
    await api.createSense(entryId, {...sense, id: crypto.randomUUID(), gloss: {}, semanticDomains: [
      {...domain, id: crypto.randomUUID(), code: '5.2', name: {pt: 'Comida'}},
    ]});
    const view = {base, entryFields: [{fieldId: 'lexemeForm'}], exampleFields: []};
    await addCustomView({...view, id: crypto.randomUUID(), name: 'Only glosses', senseFields: [{fieldId: 'gloss'}]});
    await addCustomView({...view, id: crypto.randomUUID(), name: 'Only domains', senseFields: [{fieldId: 'semanticDomains'}]});
  }, {entryId, base: ViewBase.FwLite});

  const row = projectPage.entriesList.entryRows.filter({hasText: '0000'});
  await page.locator('button:has(.i-mdi-layers)').first().click();
  await page.getByRole('tab', {name: 'Preview'}).click();
  await expect(row).toContainText(/hen\s+2\s+·.*coward\s+3\s+·/s);
  await expect(row).not.toContainText('Bird');
  await page.keyboard.press('Escape');

  await row.click();
  const preview = page.locator('[data-testid="preview-semantic-domains"]');
  await expect(preview).toHaveText([
    /^\(sem\. domains:\s+1\.6\.1\.2 - Bird, 9\.\)$/,
    /^\(sem\. domains:\s+5\.2 - Comida\.\)$/,
  ]);

  async function chooseView(name: string) {
    await page.locator('button:has(.i-mdi-layers)').first().click();
    await page.getByRole('radio', {name}).click();
    await page.keyboard.press('Escape');
  }
  await chooseView('Only domains');
  await expect(preview).toHaveCount(2);
  await chooseView('Only glosses');
  await expect(preview).toHaveCount(0);
});
