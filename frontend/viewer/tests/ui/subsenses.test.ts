import {expect, test, type Page} from '@playwright/test';
import {MorphTypeKind} from '$lib/dotnet-types/generated-types/MiniLcm/Models/MorphTypeKind';
import {ViewBase} from '$lib/dotnet-types/generated-types/MiniLcm/Models/ViewBase';
import {DemoProjectPage} from './demo-project.page';

// FieldWorks' tree: move(run(flee),walk),stay
async function seed(page: Page): Promise<{id: string; headword: string}> {
  return page.evaluate(async ({morphType}) => {
    const id = crypto.randomUUID();
    const headword = `subsenses${id.slice(0, 6)}`;
    const [move, run, flee, walk, stay] = Array.from({length: 5}, () => crypto.randomUUID());
    function sense(senseId: string, gloss: string, parentSenseId?: string) {
      return {
        id: senseId, entryId: id, parentSenseId, gloss: {en: gloss}, definition: {}, partOfSpeechId: undefined,
        semanticDomains: [], exampleSentences: [], pictures: [],
      };
    }
    await window.__PLAYWRIGHT_UTILS__.demoApi.createEntry({
      id, lexemeForm: {seh: headword}, citationForm: {}, note: {}, literalMeaning: {}, morphType,
      components: [], complexForms: [], variantOf: [], variants: [], complexFormTypes: [], publishIn: [], homographNumber: 0,
      senses: [sense(move, 'move'), sense(run, 'run', move), sense(flee, 'flee', run), sense(walk, 'walk', move), sense(stay, 'stay')],
    }, {includeComplexFormsAndComponents: true, autoAddMainPublication: false});
    return {id, headword};
  }, {morphType: MorphTypeKind.Stem});
}

async function open(page: Page) {
  const projectPage = new DemoProjectPage(page);
  await projectPage.goto();
  const {headword} = await seed(page);
  await projectPage.selectEntryByFilter(headword);
  await expect(headings(page)).toHaveCount(5);
}

function headings(page: Page) {
  return page.getByRole('heading', {level: 2, name: /^Meaning \d/});
}

function reorderButton(page: Page, index: number) {
  return headings(page).nth(index).locator('..').getByRole('button').first();
}

/** What was saved */
async function glosses(page: Page): Promise<string[]> {
  return page.evaluate(async () => {
    const entries = await window.__PLAYWRIGHT_UTILS__.demoApi.searchEntries('subsenses');
    return entries[0].senses.map(s => s.gloss.en);
  });
}

async function lefts(page: Page): Promise<number[]> {
  const boxes = await Promise.all((await headings(page).all()).map(h => h.boundingBox()));
  return boxes.map(b => Math.round(b!.x));
}

test.describe('Subsenses', () => {
  test('are numbered and indented under their meaning', async ({page}) => {
    await open(page);

    await expect(headings(page)).toHaveText(['Meaning 1', 'Meaning 1.1', 'Meaning 1.1.1', 'Meaning 1.2', 'Meaning 2'], {useInnerText: true});
    const [move, run, flee, walk, stay] = await lefts(page);
    expect(run).toBeGreaterThan(move);
    expect(flee).toBeGreaterThan(run);
    expect([walk, stay]).toEqual([run, move]);
    await expect(headings(page).nth(2).locator('..').getByRole('button', {name: 'Delete Meaning 1.1.1'})).toBeVisible();
  });

  test('are only numbered on a phone', async ({page}) => {
    await page.setViewportSize({width: 375, height: 667});
    await open(page);

    await expect(headings(page).nth(2)).toHaveText('Meaning 1.1.1', {useInnerText: true});
    expect(new Set(await lefts(page)).size).toBe(1);
  });

  test('move with their meaning', async ({page}) => {
    await open(page);

    await reorderButton(page, 0).click();
    const items = page.getByRole('menuitem');
    await expect(items).toHaveText(['1: move', '2: stay'], {useInnerText: true});
    await items.nth(1).hover();
    await expect(items).toHaveText(['1: stay', '2: move'], {useInnerText: true});
    await items.nth(1).click();

    await expect(headings(page)).toHaveText(['Meaning 1', 'Meaning 2', 'Meaning 2.1', 'Meaning 2.1.1', 'Meaning 2.2'], {useInnerText: true});
    await expect.poll(() => glosses(page)).toEqual(['stay', 'move', 'run', 'flee', 'walk']);
  });

  test('move only under their own meaning', async ({page}) => {
    await open(page);

    await reorderButton(page, 3).click();
    const items = page.getByRole('menuitem');
    await expect(items).toHaveText(['1.1: run', '1.2: walk'], {useInnerText: true});
    await items.first().hover();
    await expect(items).toHaveText(['1.1: walk', '1.2: run'], {useInnerText: true});
    await items.first().click();

    await expect(headings(page)).toHaveText(['Meaning 1', 'Meaning 1.1', 'Meaning 1.2', 'Meaning 1.2.1', 'Meaning 2'], {useInnerText: true});
    await expect.poll(() => glosses(page)).toEqual(['move', 'walk', 'run', 'flee', 'stay']);
    // "flee" is the only subsense of "run": it can only be deleted
    await expect(headings(page).nth(3).locator('..').getByRole('button')).toHaveCount(1);
  });

  test('keep their numbers, but no buttons, when a view makes every field of a meaning read-only', async ({page}) => {
    await open(page);
    await expect(headings(page).nth(2).locator('..').getByRole('button')).not.toHaveCount(0);
    await page.evaluate(base => window.__PLAYWRIGHT_UTILS__.addCustomView({
      id: crypto.randomUUID(), name: 'Only the word', base, entryFields: [{fieldId: 'lexemeForm'}],
      senseFields: [{fieldId: 'gloss', isReadOnly: true}, {fieldId: 'definition', isReadOnly: true}], exampleFields: [],
    }), ViewBase.FwLite);
    await page.locator('button:has(.i-mdi-layers)').first().click();
    await page.getByRole('radio', {name: 'Only the word'}).click();
    await page.keyboard.press('Escape');

    await expect(page.locator('[data-field-id="gloss"] input[readonly]').first()).toBeVisible();
    await expect(headings(page)).toHaveText(['Meaning 1', 'Meaning 1.1', 'Meaning 1.1.1', 'Meaning 1.2', 'Meaning 2'], {useInnerText: true});
    await expect(headings(page).nth(2).locator('..').getByRole('button')).toHaveCount(0);
    await expect(page.getByRole('button', {name: 'Add Meaning'})).toHaveCount(0);
  });

  test('stay when their meaning is deleted', async ({page}) => {
    await open(page);

    await headings(page).first().locator('..').getByRole('button').last().click();
    await page.getByRole('alertdialog').getByRole('button', {name: /Delete/}).click();

    await expect(headings(page)).toHaveText(['Meaning 1', 'Meaning 1.1', 'Meaning 2', 'Meaning 3'], {useInnerText: true});
  });

  test('open at their place from the list by gloss and from the preview', async ({page}) => {
    await open(page);
    await expect(page.locator('a[href*="#sense"]')).toHaveText(['1', '1.1', '1.1.1', '1.2', '2'], {useInnerText: true});
    expect(await page.locator('a[href*="#sense"]').evaluateAll(links => links.map(link => (link as HTMLAnchorElement).hash))).toEqual(['#sense1', '#sense2', '#sense3', '#sense4', '#sense5']);

    await page.getByTestId('sort-menu-trigger').click();
    await page.getByRole('menuitem', {name: 'Gloss A-Z'}).click();
    const rows = new DemoProjectPage(page).entriesList.entryRows;
    await expect(rows).toHaveCount(5);
    await rows.filter({hasText: 'walk'}).click();

    await expect(headings(page).filter({hasText: '1.2'})).toBeInViewport();
  });
});
