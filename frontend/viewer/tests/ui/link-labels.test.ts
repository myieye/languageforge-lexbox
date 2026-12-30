import {expect, test, type Page} from '@playwright/test';
import {MorphTypeKind} from '$lib/dotnet-types/generated-types/MiniLcm/Models/MorphTypeKind';
import type {IEntry} from '$lib/dotnet-types';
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
    await expect(badges(page).first()).toHaveAccessibleName('qbank (2 · Noun · river edge)');

    await page.evaluate(async (id) => {
      const api = window.__PLAYWRIGHT_UTILS__.demoApi;
      const entry = (await api.getEntry(id))!;
      const [first, second] = entry.senses;
      const partOfSpeech = {...second.partOfSpeech!, name: {en: 'Place name'}};
      await api.updateEntry(entry, {...entry, senses: [{...second, partOfSpeech}, first]});
    }, componentId);
    await expect(badges(page).first()).toHaveText('qbank (1 · Place name · river edge)');
  });

  test('a slow reply does not replace a newer label', async ({page}) => {
    const {componentId} = await seed(page);
    await projectPage.selectEntryByFilter('qriverbank');
    await expect(badges(page).first()).toHaveText('qbank (2 · Noun · river edge)');

    const slowReply = await page.evaluateHandle(async (id) => {
      const api = window.__PLAYWRIGHT_UTILS__.demoApi;
      const load = api.getEntriesByIds.bind(api);
      let asked = () => {}, send = () => {};
      const wasAsked = new Promise<void>(resolve => asked = resolve);
      const maySend = new Promise<void>(resolve => send = resolve);
      api.getEntriesByIds = async (ids) => {
        api.getEntriesByIds = load;
        const old = structuredClone(await load(ids));
        asked();
        await maySend;
        return old;
      };
      const entry = (await api.getEntry(id))!;
      const renamed = {...entry, senses: [entry.senses[0], {...entry.senses[1], gloss: {en: 'shore'}}]};
      await api.updateEntry(entry, renamed);
      await wasAsked;
      await api.updateEntry(renamed, {...renamed, senses: [renamed.senses[1], renamed.senses[0]]});
      return {send};
    }, componentId);
    await expect(badges(page).first()).toHaveText('qbank (1 · Noun · shore)');
    await slowReply.evaluate(async ({send}) => {
      send();
      await new Promise(resolve => setTimeout(resolve, 100));
    });
    await expect(badges(page).first()).toHaveText('qbank (1 · Noun · shore)');
  });

  test('links are read again after a lost connection, whose events are gone', async ({page}) => {
    const {componentId} = await seed(page);
    await projectPage.selectEntryByFilter('qriverbank');
    await expect(badges(page).first()).toHaveText('qbank (2 · Noun · river edge)');

    // Changes the project without an event
    async function changeWhileLost(change: 'drop first sense' | 'delete') {
      await page.evaluate(({id, change}) => {
        window.dispatchEvent(new Event('fwlite-connection-lost'));
        const {_entries} = window.__PLAYWRIGHT_UTILS__.demoApi as unknown as {_entries: IEntry[]};
        const index = _entries.findIndex(e => e.id === id);
        if (change === 'delete') _entries.splice(index, 1);
        else _entries[index] = {..._entries[index], senses: _entries[index].senses.slice(1), lexemeForm: {seh: 'qshore'}};
        window.dispatchEvent(new Event('fwlite-connection-restored'));
      }, {id: componentId, change});
    }
    await changeWhileLost('drop first sense');
    await expect(badges(page)).toHaveText(['qshore (Noun · river edge)', 'qshore', 'qother']);
    // Only the headword saved on the link is left
    await changeWhileLost('delete');
    await expect(badges(page)).toHaveText(['qbank', 'qbank', 'qother']);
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
    await page.locator('[data-field-id="components"]').getByRole('button', {name: 'Link a component'}).click();
    const dialog = page.getByRole('dialog');
    await dialog.getByPlaceholder('Find word...').fill('qbank');
    await dialog.getByText('qbank', {exact: true}).first().click();
    await dialog.getByText('river edge').last().click();
    await expect(dialog.getByRole('button', {name: 'Word or meaning:'})).toContainText('qbank (2 · Noun · river edge)');
    await dialog.getByRole('button', {name: 'Select meaning'}).click();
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

  test('on a phone a short part of speech stays readable beside a long gloss', async ({page}) => {
    await seed(page, {gloss: 'the raised ground along the edge of a river or a stream'});
    await page.setViewportSize({width: 360, height: 740});
    await projectPage.selectEntryByFilter('qriverbank');
    const badge = badges(page).first();
    await expect(badge).toContainText('Noun');
    const cut = await badge.locator('bdi').evaluateAll(parts => parts.filter(part => part.scrollWidth > part.clientWidth).map(part => part.textContent));
    expect(cut).toEqual(['the raised ground along the edge of a river or a stream']);
  });

  test('wide short parts are cut too when nothing else is left to cut', async ({page}) => {
    await seed(page, {headword: '词词词词词词词词词词', gloss: '词词词词词词', partOfSpeech: '词词词词词词'});
    await page.setViewportSize({width: 360, height: 740});
    await projectPage.selectEntryByFilter('qriverbank');
    const label = badges(page).first().locator('span', {has: page.locator('bdi')});
    await expect(label.locator('bdi')).toHaveCount(8);
    await label.evaluate(element => element.style.width = '150px');
    const [end, labelEnd] = await label.evaluate(element => [element.lastElementChild!.getBoundingClientRect().right, element.getBoundingClientRect().right]);
    expect(end).toBeLessThanOrEqual(labelEnd + 1);
  });

  test('the menu of a link shows the text that is cut off, and only then', async ({page}) => {
    await seed(page, {partOfSpeech: 'Verbo transitivo com objeto indireto preposicionado', gloss: 'edge of a river'});
    await projectPage.selectEntryByFilter('qriverbank');
    await page.setViewportSize({width: 360, height: 740});
    const full = 'qbank (2 · Verbo transitivo com objeto indireto preposicionado · edge of a river)';
    await expect(badges(page).first()).toHaveText(full);
    await badges(page).first().click();
    const menu = page.getByRole('menu');
    const heading = menu.locator('[data-slot="dropdown-menu-group-heading"]');
    await expect(heading).toHaveText(full);
    const cut = await heading.locator('bdi').evaluateAll(parts => parts.filter(part => part.scrollWidth > part.clientWidth && getComputedStyle(part).overflowX !== 'visible').length);
    expect(cut).toBe(0);
    const box = (await menu.boundingBox())!;
    expect(box.x).toBeGreaterThanOrEqual(0);
    expect(box.x + box.width).toBeLessThanOrEqual(360);

    await page.keyboard.press('Escape');
    await expect(menu).toBeHidden();
    await badges(page).last().click();
    await expect(menu.getByRole('menuitem', {name: 'Remove'})).toBeVisible();
    await expect(heading).toBeHidden();
  });

  test('a right-to-left headword keeps the order of the parts', async ({page}) => {
    await seed(page, {headword: 'بيت', gloss: 'بيت'});
    await projectPage.selectEntryByFilter('qriverbank');
    await expect(badges(page).first()).toHaveText('بيت (2 · Noun · بيت)');
    const xs = await badges(page).first().locator('bdi').evaluateAll(parts => parts.map(part => part.getBoundingClientRect().x));
    expect(xs).toHaveLength(8);
    expect(xs).toEqual(xs.toSorted((a, b) => a - b));
  });

  // Which of the two words is the variant, or the part, is easy to get wrong: the sentence has to match what is saved
  for (const {view, links} of [
    {view: 'FieldWorks Lite', links: [
      {field: 'variants', title: 'Link a variant', says: 'The word you select becomes a variant of qopen.', saved: {variant: 'qpicked', main: 'qopen'}},
      {field: 'variantOf', title: 'Link a main word', says: 'qopen becomes a variant of the word or meaning you select.', saved: {variant: 'qopen', main: 'qpicked'}},
      {field: 'components', title: 'Link a component', says: 'The word or meaning you select becomes part of qopen.', saved: {part: 'qpicked', whole: 'qopen'}},
      {field: 'complexForms', title: 'Link a whole word', says: 'qopen becomes part of the word you select.', saved: {part: 'qopen', whole: 'qpicked'}},
    ]},
    {view: 'FieldWorks Classic', links: [
      {field: 'variants', title: 'Link a variant', says: 'The entry you select becomes a variant of qopen.', saved: {variant: 'qpicked', main: 'qopen'}},
      {field: 'variantOf', title: 'Link a main entry', says: 'qopen becomes a variant of the entry or sense you select.', saved: {variant: 'qopen', main: 'qpicked'}},
      {field: 'components', title: 'Link a component', says: 'The entry or sense you select becomes a component of qopen.', saved: {part: 'qpicked', whole: 'qopen'}},
      {field: 'complexForms', title: 'Link a complex form', says: 'qopen becomes a component of the entry you select.', saved: {part: 'qopen', whole: 'qpicked'}},
    ]},
  ]) {
    for (const {field, title, says, saved} of links) {
      test(`${view}: "${title}" says which way the link goes, and saves it that way`, async ({page}) => {
        const openId = await page.evaluate(async (morphType) => {
          const blank = {
            citationForm: {}, note: {}, literalMeaning: {}, morphType, complexFormTypes: [], publishIn: [],
            components: [], complexForms: [], variantOf: [], variants: [], senses: [], homographNumber: 0,
          };
          const id = crypto.randomUUID();
          for (const entry of [{id, lexemeForm: {seh: 'qopen'}}, {id: crypto.randomUUID(), lexemeForm: {seh: 'qpicked'}}]) {
            await window.__PLAYWRIGHT_UTILS__.demoApi.createEntry({...blank, ...entry}, {includeComplexFormsAndComponents: true, autoAddMainPublication: false});
          }
          return id;
        }, MorphTypeKind.Stem);
        await projectPage.selectEntryByFilter('qopen');
        await page.locator('button:has(.i-mdi-layers)').filter({visible: true}).first().click();
        await page.getByRole('radio', {name: view}).click();
        await page.keyboard.press('Escape');

        await page.locator(`[data-field-id="${field}"]`).getByRole('button', {name: title, exact: true}).click();
        const dialog = page.getByRole('dialog', {name: title, exact: true});
        await expect(dialog).toHaveAccessibleDescription(says);
        await dialog.getByRole('textbox').fill('qpicked');
        await dialog.getByRole('row', {name: 'qpicked'}).first().click();
        await dialog.getByRole('button', {name: /^Select/}).click();
        await expect(dialog).toBeHidden();

        await expect.poll(() => page.evaluate(async (id) => {
          const entry = (await window.__PLAYWRIGHT_UTILS__.demoApi.getEntry(id))!;
          return [
            ...[...entry.variants, ...entry.variantOf].map(v => ({variant: v.variantHeadword, main: v.mainHeadword})),
            ...[...entry.components, ...entry.complexForms].map(c => ({part: c.componentHeadword, whole: c.complexFormHeadword})),
          ];
        }, openId)).toEqual([saved]);
      });
    }
  }
});
