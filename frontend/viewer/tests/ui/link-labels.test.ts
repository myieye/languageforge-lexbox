import {expect, test, type Page} from '@playwright/test';
import {MorphTypeKind} from '$lib/dotnet-types/generated-types/MiniLcm/Models/MorphTypeKind';
import {DemoProjectPage} from './demo-project.page';

type Options = {headword: string; gloss: string; partOfSpeech: string};
const defaults: Options = {headword: 'qbank', gloss: 'river edge', partOfSpeech: 'Noun'};

// A complex form with links to the 2nd sense of a word, to the word as a whole and to another word
async function seed(page: Page, options: Partial<Options> = {}) {
  return page.evaluate(async ({headword, gloss, partOfSpeech, morphType}) => {
    const api = window.__PLAYWRIGHT_UTILS__.demoApi;
    const createOptions = {includeComplexFormsAndComponents: true, autoAddMainPublication: false};
    const componentId = crypto.randomUUID(), otherId = crypto.randomUUID(), complexFormId = crypto.randomUUID();
    const senseId = crypto.randomUUID();
    const blank = {
      citationForm: {}, note: {}, literalMeaning: {}, morphType, complexFormTypes: [], publishIn: [],
      components: [], complexForms: [], variantOf: [], variants: [], senses: [], homographNumber: 0,
    };
    function sense(id: string, gloss: string, pos?: string) {
      const posId = crypto.randomUUID();
      return {
        id, entryId: componentId, gloss: {en: gloss}, definition: {}, semanticDomains: [], exampleSentences: [], pictures: [],
        ...pos ? {partOfSpeechId: posId, partOfSpeech: {id: posId, name: {en: pos}, predefined: false}} : {},
      };
    }
    function link(componentEntryId: string, componentHeadword: string, componentSenseId?: string) {
      return {
        id: crypto.randomUUID(), complexFormEntryId: complexFormId, complexFormHeadword: 'qriverbank',
        componentEntryId, componentSenseId, componentHeadword,
      };
    }
    await api.createEntry({
      ...blank, id: componentId, lexemeForm: {seh: headword},
      senses: [sense(crypto.randomUUID(), 'money', 'Verb'), sense(senseId, gloss, partOfSpeech)],
    }, createOptions);
    await api.createEntry({...blank, id: otherId, lexemeForm: {seh: 'qother'}}, createOptions);
    const components = [link(componentId, headword, senseId), link(componentId, headword), link(otherId, 'qother')];
    await api.createEntry({...blank, id: complexFormId, lexemeForm: {seh: 'qriverbank'}, components}, createOptions);
    return {componentId, complexFormId, components};
  }, {...defaults, ...options, morphType: MorphTypeKind.Stem});
}

test.describe('Link labels', () => {
  let projectPage: DemoProjectPage;

  test.beforeEach(async ({page}) => {
    projectPage = new DemoProjectPage(page);
    await projectPage.goto();
  });

  function badges(page: Page) {
    return page.locator('[data-field-id="components"]').locator('button', {has: page.locator('bdi')});
  }

  test('a link to a sense says which one, and follows changes to it', async ({page}) => {
    const {componentId} = await seed(page);
    await projectPage.selectEntryByFilter('qriverbank');
    await expect(badges(page)).toHaveText(['qbank (2 · Noun · river edge)', 'qbank', 'qother']);

    await page.evaluate(async (id) => {
      const api = window.__PLAYWRIGHT_UTILS__.demoApi;
      const entry = (await api.getEntry(id))!;
      const [first, second] = entry.senses;
      const partOfSpeech = {...second.partOfSpeech!, name: {en: 'Place name'}};
      await api.updateEntry(entry, {...entry, senses: [{...second, partOfSpeech}, first]});
    }, componentId);
    await expect(badges(page).first()).toHaveText('qbank (1 · Place name · river edge)');
  });

  test('saving the entry leaves the links as they were', async ({page}) => {
    const {complexFormId, components} = await seed(page);
    await projectPage.selectEntryByFilter('qriverbank');
    await expect(badges(page).first()).toHaveText('qbank (2 · Noun · river edge)');
    await badges(page).last().click();
    await page.getByRole('menuitem', {name: 'Remove'}).click();
    await expect(badges(page)).toHaveCount(2);
    await expect.poll(() => page.evaluate(async (id) => {
      const entry = await window.__PLAYWRIGHT_UTILS__.demoApi.getEntry(id);
      return entry?.components;
    }, complexFormId)).toEqual(components.slice(0, 2).map(({componentSenseId, ...link}) => componentSenseId ? {...link, componentSenseId} : link));
  });

  test('the picker shows the label the link will get', async ({page}) => {
    await seed(page);
    await projectPage.selectEntryByFilter('qother');
    await page.locator('[data-field-id="components"]').getByRole('button', {name: 'Component'}).click();
    const dialog = page.getByRole('dialog');
    await dialog.getByPlaceholder('Find word...').fill('qbank');
    await dialog.getByText('qbank', {exact: true}).first().click();
    await dialog.getByText('river edge').last().click();
    await expect(dialog.getByRole('button', {name: 'Word or meaning:'})).toContainText('qbank (2 · Noun · river edge)');
    await dialog.getByRole('button', {name: 'Select Meaning'}).click();
    await expect(badges(page)).toHaveText(['qbank (2 · Noun · river edge)']);
  });

  test('on a phone the part of speech gives way before the gloss and the headword', async ({page}) => {
    await seed(page, {partOfSpeech: 'Verbo transitivo com objeto indireto preposicionado', gloss: 'edge of a river'});
    await page.setViewportSize({width: 360, height: 740});
    await projectPage.selectEntryByFilter('qriverbank');
    const badge = badges(page).first();
    await expect(badge).toBeVisible();
    await expect(badge).toContainText('preposicionado');
    const cut = await badge.locator('bdi').evaluateAll(parts => parts.filter(part => part.scrollWidth > part.clientWidth).map(part => part.textContent));
    expect(cut).toEqual(['Verbo transitivo com objeto indireto preposicionado']);
    const field = (await page.locator('[data-field-id="components"]').boundingBox())!;
    const box = (await badge.boundingBox())!;
    expect(box.x + box.width).toBeLessThanOrEqual(field.x + field.width + 1);
  });

  test('a right-to-left headword keeps the order of the parts', async ({page}) => {
    await seed(page, {headword: 'بيت', gloss: 'بيت'});
    await projectPage.selectEntryByFilter('qriverbank');
    await expect(badges(page).first()).toHaveText('بيت (2 · Noun · بيت)');
    const xs = await badges(page).first().locator('bdi').evaluateAll(parts => parts.map(part => part.getBoundingClientRect().x));
    expect(xs).toHaveLength(8);
    expect(xs).toEqual(xs.toSorted((a, b) => a - b));
  });
});
