import {expect, test, type Page} from '@playwright/test';
import {AllomorphKind} from '$lib/dotnet-types/generated-types/MiniLcm/Models/AllomorphKind';
import type {IAllomorph} from '$lib/dotnet-types/generated-types/MiniLcm/Models/IAllomorph';
import {MorphTypeKind} from '$lib/dotnet-types/generated-types/MiniLcm/Models/MorphTypeKind';
import {DemoProjectPage} from './demo-project.page';

const entryId = '00000000-0000-0000-0000-00000000a110';
const otherEntryId = '00000000-0000-0000-0000-00000000a111';

function allomorph(text: string, overrides: Partial<IAllomorph> = {}): IAllomorph {
  return {
    id: crypto.randomUUID(), entryId, isLexemeForm: false, form: text ? {seh: text} : {}, morphType: MorphTypeKind.Prefix,
    kind: AllomorphKind.Affix, isAbstract: false, environments: [], ...overrides,
  };
}

const allomorphs = [
  allomorph('allomain', {isLexemeForm: true}),
  allomorph('im', {environments: [{id: crypto.randomUUID(), text: '/ _ [Labial]', name: {en: 'before a labial'}}, {id: crypto.randomUUID(), text: '/ _ m', name: {en: '/ _ m'}}]}),
  allomorph('', {environments: [{id: crypto.randomUUID(), text: '', name: {}}]}),
  allomorph('', {kind: AllomorphKind.AffixProcess}),
  allomorph('a', {morphType: MorphTypeKind.Suffix}),
  allomorph('iN', {isAbstract: true}),
];

function field(page: Page) {
  return page.locator('[data-field-id="allomorphs"]');
}

async function selectView(page: Page, name: RegExp) {
  await page.locator('button:has(.i-mdi-layers)').first().click();
  await page.getByRole('radio', {name}).click();
  await page.keyboard.press('Escape');
}

async function open(page: Page, forms: IAllomorph[] | undefined) {
  const project = new DemoProjectPage(page);
  await project.goto();
  await selectView(page, /FieldWorks Classic/);
  await page.evaluate(async ({forms, entryId, otherEntryId, morphType}) => {
    const {demoApi, setAllomorphs} = window.__PLAYWRIGHT_UTILS__;
    const [other] = await demoApi.getEntries(undefined);
    for (const [id, text] of [[entryId, 'allomain'], [otherEntryId, 'allonone']]) {
      await demoApi.createEntry({
        ...other, id, lexemeForm: {seh: text}, citationForm: {}, morphType, components: [], complexForms: [], senses: [],
      }, {} as Parameters<typeof demoApi.createEntry>[1]);
    }
    if (forms) await setAllomorphs(forms);
  }, {forms, entryId, otherEntryId, morphType: MorphTypeKind.Prefix});
  await project.selectEntryByFilter('allomain');
  await expect(page.locator('[data-field-id="lexemeForm"]')).toBeVisible();
  return project;
}

test.describe('Allomorphs', () => {
  test('lists the alternate forms in order, without edit controls', async ({page}) => {
    await open(page, allomorphs);

    const lines = field(page).getByRole('list', {name: 'Allomorphs'}).getByRole('listitem');
    await expect(lines).toHaveText([
      /^\s*im-\s+\/ _ \[Labial\]\s+before a labial\s*\/ _ m\s*$/,
      /^\s*\(no form\)\s*$/,
      /^\s*Affix process\s*$/,
      /^\s*-a\s+suffix\s*$/,
      /^\s*iN-\s+Abstract\s*$/,
    ]);
    await expect(field(page).locator('input, button, [role=textbox], [contenteditable]')).toHaveCount(0);

    const [components, shown, literalMeaning] = await Promise.all(['components', 'allomorphs', 'literalMeaning']
      .map(id => page.locator(`[data-field-id="${id}"]`).boundingBox()));
    expect(shown!.y).toBeGreaterThanOrEqual(components!.y + components!.height);
    expect(literalMeaning!.y).toBeGreaterThanOrEqual(shown!.y + shown!.height);
  });

  test('is hidden for an entry without alternate forms and in the Lite view', async ({page}) => {
    const project = await open(page, allomorphs);
    await expect(field(page)).toBeVisible();

    await project.selectEntryByFilter('allonone');
    await expect(page.getByRole('heading', {name: 'allonone'})).toBeVisible();
    await expect(field(page)).toHaveCount(0);

    await project.selectEntryByFilter('allomain');
    await expect(field(page)).toBeVisible();
    await selectView(page, /FieldWorks Lite/);
    await expect(field(page)).toHaveCount(0);
  });

  test('shows every writing system of a form, and fits on a phone', async ({page}) => {
    const long = 'x'.repeat(60);
    await open(page, [allomorph(long, {form: {seh: long, ny: 'em'}, environments: [{id: crypto.randomUUID(), text: '/ [+cons, -son, +lab] _ ([C]) [V] #', name: {}}]})]);
    await page.setViewportSize({width: 390, height: 800});

    const line = field(page).getByRole('listitem');
    await expect(line).toHaveText(/x-, em-/);
    await line.scrollIntoViewIfNeeded();
    const [box, text] = await Promise.all([line.boundingBox(), line.locator('[data-ws="seh"]').boundingBox()]);
    expect(box!.x + box!.width).toBeLessThanOrEqual(390);
    expect(text!.x + text!.width).toBeLessThanOrEqual(box!.x + box!.width);
  });

  test('says so when they cannot be loaded, and can try again', async ({page}) => {
    const project = await open(page, allomorphs);
    await project.selectEntryByFilter('allonone');
    await expect(page.getByRole('heading', {name: 'allonone'})).toBeVisible();
    const getAllomorphs = await page.evaluateHandle(entryId => {
      const {demoApi} = window.__PLAYWRIGHT_UTILS__;
      const original = demoApi.getAllomorphs.bind(demoApi);
      demoApi.getAllomorphs = id => id === entryId ? Promise.reject(new Error('no answer')) : original(id);
      return original;
    }, entryId);
    await project.selectEntryByFilter('allomain');

    await expect(field(page).getByRole('status')).toContainText("Couldn't load the allomorphs.");
    await expect(field(page).getByRole('listitem')).toHaveCount(0);
    await page.evaluate(original => void (window.__PLAYWRIGHT_UTILS__.demoApi.getAllomorphs = original), getAllomorphs);
    await field(page).getByRole('button', {name: 'Try again'}).click();
    await expect(field(page).getByRole('listitem')).toHaveCount(5);
    await expect(field(page).getByRole('status')).toHaveCount(0);
  });

  test('a right-to-left form keeps its marker and its place', async ({page}) => {
    await open(page, [allomorph('\u05d0\u05d1', {form: {seh: '\u05d0\u05d1', ny: '\u05d2\u05d3'}})]);
    const [first, second] = ['seh', 'ny'].map(ws => field(page).locator(`[data-ws="${ws}"]`));
    await expect(first).toHaveText('\u05d0\u05d1-');
    const [firstBox, secondBox] = await Promise.all([first.boundingBox(), second.boundingBox()]);
    expect(firstBox!.x).toBeLessThan(secondBox!.x);
    // a prefix is joined at its end, which is on the left
    const marker = await first.evaluate(element => {
      const range = document.createRange();
      range.setStart(element.firstChild!, 2);
      range.setEnd(element.firstChild!, 3);
      return range.getBoundingClientRect().x - element.getBoundingClientRect().x;
    });
    expect(marker).toBeLessThan(2);
  });

  test('a new word that is an allomorph of another one is found', async ({page}) => {
    await open(page, [allomorph('wentish'), allomorph('allonone', {entryId: otherEntryId})]);
    await page.getByRole('button', {name: /new (entry|word)/i}).first().click();
    const dialog = page.getByRole('dialog');
    const lexemeForm = dialog.locator('[data-field-id="lexemeForm"]').locator('input').first();

    await lexemeForm.fill('wentish');
    await expect(dialog.getByText('This entry may already exist').first()).toBeVisible();
    await dialog.getByText('This entry may already exist').first().click();
    await expect(dialog.getByRole('listitem').filter({hasText: 'Same allomorph'})).toContainText('allomain');

    // only part of it: nothing in the list would explain the match
    await lexemeForm.fill('wentis');
    await expect(dialog.getByText(/no similar entries found/i)).toBeVisible();
  });

  test('is not asked for in a Lite project', async ({page}) => {
    const errors: string[] = [];
    page.on('pageerror', e => {
      // harmless, and the app's global error handler ignores it too
      if (!e.message.includes('ResizeObserver loop')) errors.push(e.message);
    });
    const project = await open(page, undefined);
    const requests = await page.evaluateHandle(() => {
      const {demoApi} = window.__PLAYWRIGHT_UTILS__;
      const requests: string[] = [];
      const getAllomorphs = demoApi.getAllomorphs.bind(demoApi);
      demoApi.getAllomorphs = id => {
        requests.push(id);
        return getAllomorphs(id);
      };
      return requests;
    });
    for (const headword of ['allonone', 'allomain']) {
      await project.selectEntryByFilter(headword);
      await expect(page.getByRole('heading', {name: headword})).toBeVisible();
    }

    await expect(field(page)).toHaveCount(0);
    expect(await requests.jsonValue()).toEqual([]);
    expect(errors).toEqual([]);
  });
});
