import {expect, test, type Page} from '@playwright/test';

import {ViewBase} from '$lib/dotnet-types/generated-types/MiniLcm/Models/ViewBase';
import {DemoProjectPage} from './demo-project.page';

let projectPage: DemoProjectPage;
let page: Page;

const rows = () => projectPage.entriesList.entryRows;
const row = (gloss: string, headword: string) => rows().filter({hasText: gloss}).filter({hasText: headword});
const selected = () => projectPage.entriesList.selectedEntry;

/** Glosses that sort before all others in the demo project. */
async function createWord(headword: string, glosses: Record<string, string>[]): Promise<string> {
  return page.evaluate(async ({headword, glosses}) => {
    const api = window.__PLAYWRIGHT_UTILS__.demoApi;
    const [template] = await api.getEntries({
      offset: 0, count: 1, order: {field: 'Headword' as never, writingSystem: 'default', ascending: true},
    });
    const id = crypto.randomUUID();
    const senses = glosses.map(gloss => ({
      id: crypto.randomUUID(), entryId: id, gloss, definition: {}, semanticDomains: [], exampleSentences: [], pictures: [],
    }));
    await api.createEntry({...template, id, citationForm: {}, lexemeForm: {seh: headword}, homographNumber: 0, senses, components: [], complexForms: []}, {} as never);
    return id;
  }, {headword, glosses});
}

async function sortByGloss(): Promise<void> {
  await page.getByTestId('sort-menu-trigger').click();
  await page.getByRole('menuitem', {name: 'Gloss A-Z'}).click();
  await expect(page.getByTestId('sort-menu-trigger')).toHaveText('Gloss');
  await projectPage.entriesList.waitForResults();
}

test.beforeEach(async ({page: testPage}) => {
  page = testPage;
  projectPage = new DemoProjectPage(page);
  await projectPage.goto();
  await createWord('nyumbax', [{en: '_a house'}, {en: '_b home'}, {en: '_c family'}]);
  await createWord('khomox', [{en: '_a house'}]);
});

test('lists a word once per meaning, the gloss first', async () => {
  await sortByGloss();

  await expect(rows().locator('h2').first()).toHaveText('_a house');
  const texts = (await projectPage.entriesList.getVisibleEntryTexts(4)).map(text => text.replace(/\s+/g, ' '));
  expect(texts).toEqual(['_a house khomox', '_a house nyumbax', '_b home nyumbax', '_c family nyumbax']);
});

test('selects one row, opens the word at that meaning, and steps from row to row', async () => {
  await sortByGloss();
  await row('_c family', 'nyumbax').click();

  await expect(selected()).toHaveCount(1);
  await expect(selected()).toContainText('_c family');
  await expect(page.locator('#sense3')).toBeInViewport();
  await expect(page.getByTestId('place-in-list')).toHaveText(/^4 of /);

  await page.keyboard.press('Alt+PageUp');
  await expect(selected()).toContainText('_b home');
  await expect(page.getByTestId('place-in-list')).toHaveText(/^3 of /);
  await page.keyboard.press('Alt+PageUp');
  await page.keyboard.press('Alt+PageUp');
  await expect(selected()).toContainText('khomox');
});

test('focuses the meaning also in a view that hides its first fields', async () => {
  await page.evaluate(base => window.__PLAYWRIGHT_UTILS__.addCustomView({
    id: crypto.randomUUID(), name: 'No gloss field', base,
    entryFields: [{fieldId: 'lexemeForm'}], senseFields: [{fieldId: 'definition'}], exampleFields: [],
  }), ViewBase.FwLite);
  await page.getByRole('button', {name: 'View options'}).first().click();
  await page.getByRole('radio', {name: 'No gloss field (Lite)'}).click();
  await page.keyboard.press('Escape');
  await sortByGloss();
  await row('_c family', 'nyumbax').click();

  await expect(page.locator('[data-field-id="definition"]').nth(2).locator(':focus')).toHaveCount(1);
});

test('a reload keeps the order and the row', async () => {
  await sortByGloss();
  await rows().nth(8).click();
  const text = await selected().textContent();
  expect(new URL(page.url()).searchParams.get('entryId')).toMatch(/^[^.]+\.[^.]+$/);

  await page.reload();

  await expect(page.getByTestId('sort-menu-trigger')).toHaveText('Gloss');
  await expect(selected()).toHaveText(text!);
  await expect(selected()).toHaveCount(1);
});

test('a word selected in another order is found at its first gloss, and stays selected when going back', async () => {
  await projectPage.entriesList.filterByText('nyumbax');
  await row('_a house', 'nyumbax').click();
  await projectPage.entriesList.filterByText('');
  await sortByGloss();

  await expect(selected()).toHaveCount(1);
  await expect(selected()).toContainText('_a house');

  await row('_b home', 'nyumbax').click();
  await page.getByTestId('sort-menu-trigger').click();
  await page.getByRole('menuitem', {name: 'Headword A-Z', exact: true}).click();
  await expect(selected()).toHaveCount(1);
  await expect(selected()).toContainText('nyumbax');
  await expect(selected()).toBeInViewport();
});

test('meanings and words without a gloss come last, under their heading', async () => {
  await createWord('zzzemptyx', []);
  await createWord('zzzportuguesex', [{pt: 'casa'}]);
  await sortByGloss();
  await projectPage.entriesList.scrollToPercent(1);
  await projectPage.entriesList.waitForSkeletonsToResolve();
  await projectPage.entriesList.scrollToPercent(1);

  await expect(row('No gloss', 'zzzemptyx')).toBeVisible();
  await expect(row('casa', 'zzzportuguesex')).toBeVisible();
  const heading = page.getByTestId('no-gloss-heading');
  await expect(async () => {
    if (!await heading.isVisible()) await projectPage.entriesList.wheelScroll(-1500);
    await expect(heading).toHaveText('Without a gloss (English)', {timeout: 100});
  }).toPass();
});

test('sorts by another analysis language', async () => {
  await createWord('zzzportuguesex', [{pt: '_a casa'}]);
  await sortByGloss();
  await page.getByTestId('sort-ws-trigger').click();
  await page.getByRole('menuitem', {name: 'Portuguese'}).click();

  await expect(rows().first()).toContainText('_a casa');
});

test('follows an edited gloss, and steps on when the meaning is deleted', async () => {
  await sortByGloss();
  await row('_a house', 'nyumbax').click();
  const [entryId, senseId] = new URL(page.url()).searchParams.get('entryId')!.split('.');
  const change = (glossOrDelete?: string) => page.evaluate(async ({entryId, senseId, gloss}) => {
    const api = window.__PLAYWRIGHT_UTILS__.demoApi;
    const entry = (await api.getEntry(entryId))!;
    const after = {...entry, senses: gloss
      ? entry.senses.map(s => s.id === senseId ? {...s, gloss: {en: gloss}} : s)
      : entry.senses.filter(s => s.id !== senseId)};
    await api.updateEntry(entry, after);
  }, {entryId, senseId, gloss: glossOrDelete});

  await change('_d building');
  await expect(rows().nth(3)).toContainText('_d building');
  await expect(selected()).toContainText('_d building');

  await change();
  await expect(rows().filter({hasText: '_d building'})).toHaveCount(0);
  await expect(selected()).toHaveCount(0);
  await page.keyboard.press('Alt+PageUp');
  await expect(selected()).toContainText('_c family');
});

test('goes to a letter of the glosses', async () => {
  await sortByGloss();
  await page.getByRole('button', {name: /^Go to letter/}).click();
  await page.getByRole('toolbar', {name: 'Go to letter'}).getByRole('button', {name: 'H', exact: true}).click();
  await projectPage.entriesList.waitForSkeletonsToResolve();

  await expect(page.getByRole('button', {name: 'Go to letter, now at H'})).toBeVisible();
  await expect(page.locator('[role="row"]:focus h2')).toHaveText(/^\s*h/i);
});

/** The word and the meaning of the selected row. */
function selectedIds(): [string, string] {
  return new URL(page.url()).searchParams.get('entryId')!.split('.') as [string, string];
}

type Glosses = {id: string, gloss: Record<string, string>}[];
/** Changes a word's meanings as a sync or another window would. */
async function changeMeanings(entryId: string, senses: Glosses): Promise<void> {
  await page.evaluate(async ({entryId, senses}) => {
    const api = window.__PLAYWRIGHT_UTILS__.demoApi;
    const entry = (await api.getEntry(entryId))!;
    const empty = {definition: {}, semanticDomains: [], exampleSentences: [], pictures: []};
    await api.updateEntry(entry, {...entry, senses: senses.map(({id, gloss}) => ({
      ...entry.senses.find(s => s.id === id) ?? {...empty, id, entryId}, gloss,
    }))});
  }, {entryId, senses});
}

test('typing stays in its meaning while meanings before it come and go and its row moves', async () => {
  await sortByGloss();
  await row('_b home', 'nyumbax').click();
  const [entryId, senseId] = selectedIds();
  const input = page.locator('#sense2').locator('..').locator('[data-field-id="gloss"] input').first();
  await expect(input).toBeFocused();
  await input.press('End');
  await page.keyboard.type(' one');

  await changeMeanings(entryId, [{id: crypto.randomUUID(), gloss: {en: '_0 new'}}, {id: senseId, gloss: {en: '_b home'}}]);
  await expect(rows().filter({hasText: '_0 new'})).toBeVisible();
  await page.keyboard.type(' two');
  await page.keyboard.press('Tab');

  await expect(selected()).toContainText('_b home one two');
  await expect(rows().filter({hasText: '_0 new'})).toHaveCount(1);
  expect(selectedIds()).toEqual([entryId, senseId]);
  const saved = await page.evaluate(id => window.__PLAYWRIGHT_UTILS__.demoApi.getEntry(id), entryId);
  expect(saved!.senses.map(s => s.gloss.en)).toEqual(['_0 new', '_b home one two']);
});

test('a meaning moved to another word leaves the open word open, with no row selected', async () => {
  const target = await createWord('targetx', [{en: '_z target'}]);
  await sortByGloss();
  await row('_b home', 'nyumbax').click();
  const [entryId, senseId] = selectedIds();
  const senses = await page.evaluate(id => window.__PLAYWRIGHT_UTILS__.demoApi.getEntry(id).then(e => e!.senses), entryId);

  await changeMeanings(entryId, senses.filter(s => s.id !== senseId));
  await changeMeanings(target, [{id: senseId, gloss: {en: '_b home'}}]);

  await expect(row('_b home', 'targetx')).toBeVisible();
  await expect(selected()).toHaveCount(0);
  await expect(page.locator('[data-field-id="gloss"]')).toHaveCount(2);
  await expect(page.locator('[data-field-id="lexemeForm"] input').first()).toHaveValue('nyumbax');
  await page.keyboard.press('Alt+PageDown');
  await expect(selected()).toContainText('_b home');
});

test('a deleted word leaves no other row selected', async () => {
  await sortByGloss();
  await row('_b home', 'nyumbax').click();
  await page.evaluate(id => window.__PLAYWRIGHT_UTILS__.demoApi.deleteEntry(id), selectedIds()[0]);

  await expect(rows().filter({hasText: 'nyumbax'})).toHaveCount(0);
  await expect(selected()).toHaveCount(0);
});

test('switching the language of the glosses keeps the meaning', async () => {
  await createWord('twox', [{en: '_x', pt: '_q'}, {en: '_a one', pt: '_z dois'}]);
  await sortByGloss();
  await row('_a one', 'twox').click();
  const ids = selectedIds();
  await page.getByTestId('sort-ws-trigger').click();
  await page.getByRole('menuitem', {name: 'Portuguese'}).click();

  await expect(selected()).toContainText('_z dois');
  await expect(selected()).toHaveCount(1);
  expect(selectedIds()).toEqual(ids);
});

test('a link with only the word opens it at its first row, and Back returns from row to row', async () => {
  await sortByGloss();
  const entryId = await page.evaluate(async () => (await window.__PLAYWRIGHT_UTILS__.demoApi.getEntries({
    offset: 40, count: 1, order: {field: 'Headword' as never, writingSystem: 'default', ascending: true},
  }))[0].id);
  await page.goto(`/testing/project-view/browse?entryId=${entryId}&entryOpen=true`);
  await expect(page.getByTestId('sort-menu-trigger')).toHaveText('Gloss');
  await expect(selected()).toHaveCount(1);
  await expect(page.getByTestId('place-in-list')).toHaveText(/^\d+ of /);
  const first = await selected().textContent();

  await page.keyboard.press('Alt+PageDown');
  await expect(selected()).not.toHaveText(first!);
  await page.goBack();
  await expect(selected()).toHaveText(first!);
});

test('a search lists the meanings that match, or all of a word that matches', async () => {
  await createWord('wordx', [{en: 'qqfirst'}, {en: 'other', pt: 'qqsegundo'}, {en: 'neither'}]);
  await createWord('qqword', [{en: 'zz any'}]);
  await sortByGloss();
  await projectPage.entriesList.filterByText('qq');

  await expect(rows()).toHaveCount(3);
  await expect(rows().nth(0)).toContainText('other');
  await expect(rows().nth(0).getByTestId('match-line')).toContainText('qqsegundo');
  await expect(rows().nth(1)).toContainText('qqfirst');
  await expect(rows().nth(2)).toContainText('qqword');
});

test('names the match in the meaning of the row', async () => {
  const id = await createWord('wordx', [{en: 'qqqone'}, {en: 'two'}]);
  await page.evaluate(async id => {
    const api = window.__PLAYWRIGHT_UTILS__.demoApi;
    const entry = (await api.getEntry(id))!;
    const text = (value: string) => ({en: {spans: [{text: value, ws: 'en'}]}} as never);
    await api.updateEntry(entry, {...entry, senses: [
      {...entry.senses[0], gloss: {en: 'one'}, definition: text('zzz in the first')},
      {...entry.senses[1], definition: text('zzz in the second')},
    ]});
  }, id);
  await sortByGloss();
  await projectPage.entriesList.filterByText('zzz');
  await page.getByRole('button', {name: /in definitions, examples, notes and custom fields/i}).click();

  const more = page.locator('[data-more-row]');
  await expect(more).toHaveCount(2);
  await expect(more.filter({hasText: 'one'}).getByTestId('match-line')).toContainText('in the first');
  await expect(more.filter({hasText: 'two'}).getByTestId('match-line')).toContainText('in the second');
});
