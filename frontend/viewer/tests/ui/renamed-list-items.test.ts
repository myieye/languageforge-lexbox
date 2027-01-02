import {expect, test} from '@playwright/test';

import {DemoProjectPage} from './demo-project.page';
import {MorphTypeKind} from '$lib/dotnet-types/generated-types/MiniLcm/Models/MorphTypeKind';

// A word stores a copy of its semantic domains, publications and complex form types, which a rename doesn't reach.
test('renamed list items show their new name on a word, deleted ones the name the word kept', async ({page}) => {
  const projectPage = new DemoProjectPage(page);
  await projectPage.goto();
  const current = await page.evaluate(async (morphType) => {
    const api = window.__PLAYWRIGHT_UTILS__.demoApi;
    const [domain] = await api.getSemanticDomains();
    const [publication] = await api.getPublications();
    const [type] = await api.getComplexFormTypes();
    const old = {en: 'Old name'};
    const id = crypto.randomUUID();
    await api.createEntry({
      id,
      lexemeForm: {seh: 'qrenamed'},
      citationForm: {},
      senses: [{
        id: crypto.randomUUID(), entryId: id, gloss: {en: 'gloss'}, definition: {}, exampleSentences: [], pictures: [],
        semanticDomains: [{...domain, name: old}, {...domain, id: crypto.randomUUID(), code: '9.9', name: {en: 'Deleted domain'}}],
      }],
      note: {},
      literalMeaning: {},
      morphType,
      components: [],
      complexForms: [],
      variantOf: [],
      variants: [],
      complexFormTypes: [{...type, name: old}],
      publishIn: [{...publication, name: old}],
      homographNumber: 0,
    }, {includeComplexFormsAndComponents: true, autoAddMainPublication: false});
    return {domain: domain.name.en, publication: publication.name.en, type: type.name.en};
  }, MorphTypeKind.Stem);

  await projectPage.entriesList.filterByText('qrenamed');
  await projectPage.entriesList.entryRows.filter({hasNotText: 'Add to dictionary'}).filter({hasText: 'qrenamed'}).click();

  await expect(page.locator('[data-field-id="semanticDomains"]')).toContainText(current.domain);
  await expect(page.locator('[data-field-id="semanticDomains"]')).toContainText('9.9 Deleted domain');
  await expect(page.locator('[data-field-id="complexFormTypes"]')).toContainText(current.type);
  await expect(page.locator('[data-field-id="publishIn"]')).toContainText(current.publication);
  await expect(page.getByText('Old name')).toHaveCount(0);
});
