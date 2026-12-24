import {expect, test, type Page} from '@playwright/test';
import {MorphTypeKind} from '$lib/dotnet-types/generated-types/MiniLcm/Models/MorphTypeKind';
import {ViewBase} from '$lib/dotnet-types/generated-types/MiniLcm/Models/ViewBase';
import type {IEntry, IPartOfSpeech, ISense} from '$lib/dotnet-types';
import {DemoProjectPage} from './demo-project.page';

const noun = 'a8e41fd3-e343-4c7c-aa05-01ea3dd5cfb5';
const verb = '86ff66f6-0774-407a-a0dc-3eeaf873daf7';
/** Not in the project's list, as when a sync brought it after the list was loaded */
const newPartOfSpeech: IPartOfSpeech = {id: '00000000-0000-0000-0000-0000000000aa', name: {en: 'Intransitive verb of motion'}, predefined: false};

type Seeded = {part: string; partId: string; wholeId: string; whole: string; senseIds: string[]};

/** `part` is a homograph with a noun, a verb and a third meaning. `whole` has links to each of them, and is a variant of the 2nd. */
async function open(page: Page, {gloss = 'to dance'}: {gloss?: string} = {}): Promise<{projectPage: DemoProjectPage; seeded: Seeded}> {
  const projectPage = new DemoProjectPage(page);
  await projectPage.goto();
  const seeded = await page.evaluate(async ({morphType, noun, verb, newPartOfSpeech, gloss}) => {
    const api = window.__PLAYWRIGHT_UTILS__.demoApi;
    const suffix = crypto.randomUUID().slice(0, 6);
    const options = {includeComplexFormsAndComponents: true, autoAddMainPublication: false};
    function blank(headword: string): IEntry {
      return {
        id: crypto.randomUUID(), lexemeForm: {seh: headword}, citationForm: {}, senses: [], note: {}, literalMeaning: {},
        morphType, components: [], complexForms: [], complexFormTypes: [], variantOf: [], variants: [], publishIn: [], homographNumber: 0,
      };
    }
    const part = {...blank(`ldpart${suffix}`), homographNumber: 2};
    const whole = blank(`ldwhole${suffix}`);
    part.senses = [
      {partOfSpeechId: noun, gloss: {en: 'a dance'}},
      {partOfSpeechId: verb, gloss: {en: gloss}},
      {partOfSpeechId: newPartOfSpeech.id, partOfSpeech: newPartOfSpeech, gloss: {}},
    ].map(sense => ({...sense, id: crypto.randomUUID(), entryId: part.id, definition: {}, semanticDomains: [], exampleSentences: [], pictures: []} as ISense));
    whole.components = part.senses.map(({id}) => ({
      id: crypto.randomUUID(), complexFormEntryId: whole.id, complexFormHeadword: whole.lexemeForm.seh,
      componentEntryId: part.id, componentSenseId: id, componentHeadword: 'stale',
    }));
    const variant = {
      id: crypto.randomUUID(), variantEntryId: whole.id, variantHeadword: whole.lexemeForm.seh,
      mainEntryId: part.id, mainSenseId: part.senses[1].id, mainHeadword: 'stale', types: [], hideMinorEntry: false, comment: {},
    };
    whole.variantOf = [variant];
    part.variants = [variant];
    await api.createEntry(part, options);
    await api.createEntry(whole, options);
    return {part: part.lexemeForm.seh, partId: part.id, whole: whole.lexemeForm.seh, wholeId: whole.id, senseIds: part.senses.map(s => s.id)};
  }, {morphType: MorphTypeKind.Stem, noun, verb, newPartOfSpeech, gloss});
  return {projectPage, seeded};
}

function field(page: Page, id: string) {
  return page.locator(`[data-field-id="${id}"]`);
}

function labels(page: Page, id: string) {
  return field(page, id).getByTestId('link-label');
}

/** Someone else changes the entry. With `silent`, no event says so. */
async function change(page: Page, id: string, senses: 'reverse' | 'drop first', silent = false) {
  await page.evaluate(async ({id, senses, silent}) => {
    const api = window.__PLAYWRIGHT_UTILS__.demoApi;
    const entry = (await api.getEntry(id))!;
    const after = {...entry, senses: senses === 'reverse' ? entry.senses.toReversed() : entry.senses.slice(1)};
    if (!silent) return void await api.updateEntry(entry, after);
    const {_entries} = api as unknown as {_entries: IEntry[]};
    _entries.find(e => e.id === id)!.senses = after.senses;
  }, {id, senses, silent});
}

test.describe('Link details', () => {
  test('every kind of link names the meaning by number, part of speech and gloss, and follows changes made meanwhile', async ({page}) => {
    const {projectPage, seeded: {part, partId, whole}} = await open(page);
    await projectPage.selectEntryByFilter(whole);

    await expect(labels(page, 'components')).toHaveText([
      `${part}₂ (1 · Noun · a dance)`, `${part}₂ (2 · Verb · to dance)`, `${part}₂ (3 · ${newPartOfSpeech.name.en})`]);
    await expect(labels(page, 'variantOf')).toHaveText([`${part}₂ (2 · Verb · to dance)`]);

    await change(page, partId, 'reverse');
    await expect(labels(page, 'components')).toHaveText([
      `${part}₂ (3 · Noun · a dance)`, `${part}₂ (2 · Verb · to dance)`, `${part}₂ (1 · ${newPartOfSpeech.name.en})`]);

    await change(page, partId, 'drop first');
    await expect(labels(page, 'components')).toHaveText([
      `${part}₂ (2 · Noun · a dance)`, `${part}₂ (1 · Verb · to dance)`, `${part}₂`]);
    await expect(labels(page, 'variantOf')).toHaveText([`${part}₂ (1 · Verb · to dance)`]);
  });

  test('the numbers are read again after a lost connection, whose events are gone', async ({page}) => {
    const {projectPage, seeded: {part, partId, whole}} = await open(page);
    await projectPage.selectEntryByFilter(whole);
    await expect(labels(page, 'variantOf')).toHaveText([`${part}₂ (2 · Verb · to dance)`]);
    await page.evaluate(() => window.dispatchEvent(new Event('fwlite-connection-lost')));
    await change(page, partId, 'drop first', true);
    await page.evaluate(() => window.dispatchEvent(new Event('fwlite-connection-restored')));
    await expect(labels(page, 'variantOf')).toHaveText([`${part}₂ (1 · Verb · to dance)`]);

    await page.evaluate(id => {
      window.dispatchEvent(new Event('fwlite-connection-lost'));
      const {_entries} = window.__PLAYWRIGHT_UTILS__.demoApi as unknown as {_entries: IEntry[]};
      _entries.splice(_entries.findIndex(e => e.id === id), 1);
      window.dispatchEvent(new Event('fwlite-connection-restored'));
    }, partId);
    // Deleted: only what the link itself says is left
    await expect(labels(page, 'variantOf')).toHaveText(['stale']);
  });

  test('a variant of a meaning says which one on the main word, also right after a reorder there', async ({page}) => {
    const {projectPage, seeded: {part, partId, whole}} = await open(page);
    await projectPage.selectEntryByFilter(part);
    const chip = field(page, 'variants').getByRole('button').filter({hasText: whole});
    await expect(chip).toContainText('of meaning 2 · Verb · to dance');
    await change(page, partId, 'drop first');
    await expect(chip).toContainText('of meaning 1 · Verb · to dance');
  });

  test('a view without the part of speech leaves it out', async ({page}) => {
    const {projectPage, seeded: {part, whole}} = await open(page);
    await page.evaluate(({base}) => window.__PLAYWRIGHT_UTILS__.addCustomView({
      id: crypto.randomUUID(), name: 'No part of speech', base,
      entryFields: [{fieldId: 'lexemeForm'}, {fieldId: 'components'}], senseFields: [{fieldId: 'gloss'}], exampleFields: [],
    }), {base: ViewBase.FwLite});
    await page.getByRole('button').filter({has: page.locator('.i-mdi-layers')}).first().click();
    await page.getByRole('radio', {name: 'No part of speech (Lite)'}).click();
    await page.keyboard.press('Escape');
    await projectPage.selectEntryByFilter(whole);
    await expect(labels(page, 'components')).toHaveText([`${part}₂ (1 · a dance)`, `${part}₂ (2 · to dance)`, `${part}₂ (3)`]);
  });

  test('the picker names the selected meaning the same way, and saving adds nothing to the link', async ({page}) => {
    const {projectPage, seeded: {part, whole, wholeId, senseIds}} = await open(page);
    await projectPage.selectEntryByFilter(whole);
    await page.evaluate(() => {
      const api = window.__PLAYWRIGHT_UTILS__.demoApi;
      const saved = api.updateEntry.bind(api);
      const requests: IEntry[] = [];
      Object.assign(window, {requests});
      api.updateEntry = (before, after) => {
        requests.push(before, after);
        return saved(before, after);
      };
    });
    // Make room for a second link to the same meaning
    await field(page, 'variantOf').getByRole('button').filter({hasText: part}).click();
    await page.getByRole('menuitem', {name: 'Remove'}).click();
    await field(page, 'variantOf').getByRole('button', {name: 'Variant of', exact: true}).click();
    const dialog = page.getByRole('dialog', {name: 'Add variant of'});
    await dialog.getByPlaceholder('Find word...').fill(part);
    await dialog.getByRole('row', {name: part}).first().click();
    await expect(dialog.getByTestId('link-label')).toHaveText(`${part}₂`);
    await dialog.getByText(/·\s*to dance$/).click();
    await expect(dialog.getByTestId('link-label')).toHaveText(`${part}₂ (2 · Verb · to dance)`);
    await dialog.getByRole('button', {name: /^Select/}).click();
    await expect(labels(page, 'variantOf')).toHaveText([`${part}₂ (2 · Verb · to dance)`]);

    const readLinks = () => page.evaluate(id => (window as unknown as {requests: IEntry[]}).requests
      .filter(entry => entry.id === id).map(({components, variantOf}) => ({components, variantOf})), wholeId);
    await expect.poll(async () => (await readLinks()).at(-1)?.variantOf.map(v => v.mainSenseId)).toEqual([senseIds[1]]);
    for (const {components, variantOf} of await readLinks()) {
      for (const component of components) {
        expect(Object.keys(component).sort()).toEqual(
          ['complexFormEntryId', 'complexFormHeadword', 'componentEntryId', 'componentHeadword', 'componentSenseId', 'id']);
      }
      for (const variant of variantOf) {
        expect(Object.keys(variant).sort()).toEqual(
          ['comment', 'hideMinorEntry', 'id', 'mainEntryId', 'mainHeadword', 'mainSenseId', 'types', 'variantEntryId', 'variantHeadword']);
      }
    }
  });

  test('on a phone the numbers stay readable, nothing sticks out, and the menu has the whole text', async ({page}) => {
    const gloss = 'to move the whole body to music together with many other people';
    await page.setViewportSize({width: 320, height: 700});
    const {projectPage, seeded: {part, partId, whole}} = await open(page, {gloss});
    await page.evaluate(async ({partId, newPartOfSpeech}) => {
      const api = window.__PLAYWRIGHT_UTILS__.demoApi;
      const entry = (await api.getEntry(partId))!;
      const senses = entry.senses.map(sense => ({...sense, partOfSpeechId: newPartOfSpeech.id, partOfSpeech: newPartOfSpeech}));
      await api.updateEntry(entry, {...entry, senses});
    }, {partId, newPartOfSpeech});
    await projectPage.selectEntryByFilter(whole);

    const label = labels(page, 'components').nth(1);
    const full = `${part}₂ (2 · ${newPartOfSpeech.name.en} · ${gloss})`;
    await expect(label).toHaveText(full);
    const fieldBox = (await field(page, 'components').boundingBox())!;
    const chipBox = (await label.locator('xpath=ancestor::button').boundingBox())!;
    expect(chipBox.x + chipBox.width).toBeLessThanOrEqual(fieldBox.x + fieldBox.width);
    const parts = await label.locator('> *').evaluateAll(parts => {
      const end = parts[0].parentElement!.getBoundingClientRect().right;
      return parts.map(part => ({
        text: part.textContent, whole: part.scrollWidth <= part.clientWidth || getComputedStyle(part).overflow !== 'hidden',
        inside: part.getBoundingClientRect().right <= end + 0.5, width: part.getBoundingClientRect().width,
      }));
    });
    expect(parts.every(part => part.inside && part.width > 0)).toBe(true);
    // The headword and every number and bracket are whole, the rest gives way
    expect(parts.filter(part => !part.whole).map(part => part.text)).toEqual([newPartOfSpeech.name.en, gloss]);

    await label.click();
    await expect(page.getByRole('menu')).toContainText(full);
    await expect(page.getByRole('menuitem', {name: 'Go to Word'})).toBeVisible();
  });
});
