import {expect, test, type Page} from '@playwright/test';
import type {IEntry, ISense, IVariant} from '$lib/dotnet-types';
import {DemoProjectPage} from './demo-project.page';

const MAIN = '0b6e4c5a-0000-4000-8000-0000000000a1';
const OTHER = '0b6e4c5a-0000-4000-8000-0000000000a2';
const VARIANT = '0b6e4c5a-0000-4000-8000-0000000000a3';

let projectPage: DemoProjectPage;

const rows = () => projectPage.entriesList.entryRows;
const row = (gloss: string, headword: string) => rows().filter({hasText: gloss}).filter({hasText: headword});
const selected = () => projectPage.entriesList.selectedEntry;

/** Glosses with "_" sort before all others in the demo project. */
function word(id: string, form: string, glosses: ISense['gloss'][], more: object = {}): IEntry {
  return {
    id, lexemeForm: {seh: form}, citationForm: {}, literalMeaning: {}, note: {}, morphType: 'Stem', homographNumber: 0,
    senses: glosses.map((gloss, i) => ({id: id.replace('-0000-', `-000${i + 1}-`), entryId: id, gloss, definition: {}, semanticDomains: [], exampleSentences: [], pictures: []})),
    components: [], complexForms: [], complexFormTypes: [], variantOf: [], variants: [], publishIn: [], ...more,
  } as IEntry;
}

async function openInGlossOrder(page: Page, entries: IEntry[]): Promise<void> {
  projectPage = new DemoProjectPage(page);
  await projectPage.goto();
  await page.evaluate(async entries => {
    await window.__PLAYWRIGHT_UTILS__.enableComments();
    for (const entry of entries) await window.__PLAYWRIGHT_UTILS__.demoApi.createEntry(entry, {includeComplexFormsAndComponents: true, autoAddMainPublication: false});
  }, entries);
  await page.getByTestId('sort-menu-trigger').click();
  await page.getByRole('menuitem', {name: 'Gloss A-Z'}).or(page.getByRole('button', {name: 'Gloss A-Z'})).click();
  await expect(page.getByTestId('sort-menu-trigger')).toHaveText('Gloss');
  await projectPage.entriesList.waitForResults();
}

function rowTexts(count: number): Promise<string[]> {
  return projectPage.entriesList.getVisibleEntryTexts(count).then(texts => texts.map(text => text.replace(/\s+/g, ' ').trim()));
}

for (const width of [1280, 360]) {
  test(`a variant is marked, and says what it belongs to when it has no gloss (${width}px)`, async ({page}) => {
    await page.setViewportSize({width, height: 720});
    const link = {id: 'v', variantEntryId: VARIANT, mainEntryId: MAIN, mainHeadword: 'nyumbax', types: [], hideMinorEntry: false, comment: {}} as IVariant;
    await openInGlossOrder(page, [
      word(MAIN, 'nyumbax', [{en: '_a house'}]),
      word(VARIANT, 'nhumbax', [{en: '_b dwelling with a rather long gloss that needs more than one line'}, {}], {variantOf: [link]}),
    ]);

    await expect(row('_a house', 'nyumbax').getByTestId('variant-badge')).toHaveCount(0);
    await expect(row('_b dwelling', 'nhumbax').getByTestId('variant-badge')).toBeInViewport({ratio: 1});

    await projectPage.entriesList.filterByText('nhumbax');
    const withoutGloss = rows().filter({hasNotText: '_b dwelling'}).filter({hasNotText: 'Add to dictionary'});
    await expect(withoutGloss.getByRole('heading')).toContainText('Variant of nyumbax');
    await expect(withoutGloss.getByTestId('variant-badge')).toBeVisible();
    await expect(withoutGloss).not.toContainText('No gloss');
  });
}

test('the texts of a row say which language they are in', async ({page}) => {
  await openInGlossOrder(page, [word(MAIN, 'nyumbax', [{en: '_a house'}]), word(OTHER, 'khomox', [{pt: 'casa'}])]);

  await expect(row('_a house', 'nyumbax').locator('[lang]')).toHaveText(['_a house', 'nyumbax']);
  await expect(row('_a house', 'nyumbax').locator('h2 [lang="en"][data-ws="en"]')).toHaveText('_a house');
  await expect(row('_a house', 'nyumbax').locator('[lang="seh"][data-ws="seh"]')).toHaveText('nyumbax');

  await projectPage.entriesList.filterByText('khomox');
  await expect(row('casa', 'khomox').locator('h2 [lang="pt"][data-ws="pt"]')).toHaveText('casa');
});

// Many steps: a merge, and its undo
test('merging puts the meanings under the other word, and the undo puts them back', async ({page}) => {
  test.setTimeout(60_000);
  await openInGlossOrder(page, [
    word(MAIN, 'kalumba', [{en: '_a child'}, {en: '_b beginner'}], {homographNumber: 1}),
    word(OTHER, 'kalumba', [{en: '_a child'}, {en: '_c young'}], {homographNumber: 2}),
  ]);
  const before = ['_a child kalumba1', '_a child kalumba2', '_b beginner kalumba1', '_c young kalumba2'];
  expect(await rowTexts(4)).toEqual(before);

  await row('_c young', 'kalumba').click();
  await page.locator('header button').filter({has: page.locator('.i-mdi-dots-vertical')}).click();
  await page.getByRole('menuitem', {name: 'Merge with another word'}).click();
  await page.getByTestId('merge-candidate').filter({hasText: 'beginner'}).click();
  await page.getByRole('button', {name: 'Merge words'}).click();

  await expect(page.getByText('Merged kalumba₂ into kalumba₁')).toBeVisible();
  await expect(row('_c young', 'kalumba1')).toBeVisible();
  expect(await rowTexts(4)).toEqual(['_a child kalumba1', '_a child kalumba1', '_b beginner kalumba1', '_c young kalumba1']);
  await expect(selected()).toHaveCount(1);
  await expect(selected()).toContainText('_a child');

  await page.getByRole('button', {name: 'Undo', exact: true}).click();
  await expect(row('_c young', 'kalumba2')).toBeVisible();
  expect(await rowTexts(4)).toEqual(before);
  await expect(selected()).toHaveCount(1);
  await expect(selected()).toContainText('kalumba2');
});

test('unread comments list every meaning of the word, which stay while they are read', async ({page}) => {
  await openInGlossOrder(page, [word(MAIN, 'nyumbax', [{en: '_a house'}, {en: '_b home'}])]);
  await page.evaluate(async entryId => {
    const api = window.__PLAYWRIGHT_UTILS__.demoApi;
    const now = new Date().toISOString();
    await api.createCommentThread(
      {id: 't1', subjectId: entryId, subjectType: 'Entry' as never, status: 'Open' as never, authorId: 'someone', createdAt: now, updatedAt: now},
      {id: 'c1', commentThreadId: 't1', text: 'really?', authorId: 'someone', authorName: 'Someone', createdAt: now, updatedAt: now});
    await api.markCommentsUnread(['c1']);
  }, MAIN);
  await page.getByRole('button', {name: '1 unread comment'}).click();
  await expect(rows()).toHaveCount(2);

  await row('_b home', 'nyumbax').click();
  await expect(page.getByTestId('place-in-list')).toHaveText('2 of 2');
  await page.getByRole('button', {name: /Unread/}).filter({hasText: 'really?'}).click();
  await expect(page.getByRole('button', {name: '1 unread comment'})).toBeHidden();
  await expect(page.getByRole('button', {name: 'Comments', exact: true})).toBeVisible();
  await expect(selected()).toContainText('_b home');
  await expect(rows()).toHaveCount(2);
});

test('a filter goes by the meaning, says how many it hides, and clearing it keeps the row selected', async ({page}) => {
  const both = word(MAIN, 'nyumbax', [{en: '_a house'}, {en: '_b home'}]);
  both.senses[0].semanticDomains = [{id: 'd', code: '9.9', name: {en: 'Test'}, abbreviation: {}, predefined: false}] as unknown as ISense['semanticDomains'];
  await openInGlossOrder(page, [both]);
  await page.getByRole('button', {name: 'Toggle filters'}).click();
  await page.getByRole('button', {name: 'Entries missing...'}).click();
  await page.getByRole('option', {name: 'Semantic domain'}).click();
  await page.keyboard.press('Escape');

  await expect(row('_b home', 'nyumbax')).toBeVisible();
  await expect(row('_a house', 'nyumbax')).toHaveCount(0);

  await projectPage.entriesList.filterByText('nyumbax');
  await expect(row('_b home', 'nyumbax')).toHaveCount(1);
  await expect(row('_a house', 'nyumbax')).toHaveCount(0);
  await expect(page.getByText('1 hidden by filters.', {exact: true})).toBeVisible();
  await row('_b home', 'nyumbax').click();
  await expect(page.getByTestId('place-in-list')).toHaveText('1 of 1');
  await page.getByRole('button', {name: 'Clear filters'}).first().click();
  await expect(row('_a house', 'nyumbax')).toHaveCount(1);
  await expect(selected()).toContainText('_b home');
  await expect(page.getByTestId('place-in-list')).toHaveText('2 of 2');
});

test('marking a word as reviewed goes on to the next word, not to its next gloss', async ({page}) => {
  await openInGlossOrder(page, [word(MAIN, 'nyumbax', [{en: '_a house'}, {en: '_b home'}]), word(OTHER, 'khomox', [{en: '_c lane'}])]);
  await page.evaluate(id => window.__PLAYWRIGHT_UTILS__.demoApi.receiveChange(id, () => undefined), OTHER);
  await page.evaluate(id => window.__PLAYWRIGHT_UTILS__.demoApi.receiveMarks([id]), MAIN);
  await page.evaluate(id => window.__PLAYWRIGHT_UTILS__.demoApi.receiveChange(id, () => undefined), MAIN);
  await page.getByRole('button', {name: /to review$/}).click();
  await page.getByRole('row').filter({hasText: '_a house'}).click();
  await expect(page.locator('header h2')).toContainText('nyumbax');
  const mark = page.getByTestId('review-bar').getByRole('button', {name: 'Mark reviewed'});
  await expect(mark).toHaveAttribute('aria-disabled', 'false');
  await mark.click();
  await expect(page.locator('header h2')).toContainText('khomox');
  await expect(page.getByRole('row').filter({hasText: '_b home'})).toHaveCount(0);
});
