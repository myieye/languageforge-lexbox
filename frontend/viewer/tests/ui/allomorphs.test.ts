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

    const [complexFormTypes, shown, literalMeaning] = await Promise.all(['complexFormTypes', 'allomorphs', 'literalMeaning']
      .map(id => page.locator(`[data-field-id="${id}"]`).boundingBox()));
    expect(shown!.y).toBeGreaterThanOrEqual(complexFormTypes!.y + complexFormTypes!.height);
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

  test('is not asked for in a Lite project', async ({page}) => {
    const errors: string[] = [];
    page.on('pageerror', e => errors.push(e.message));
    await open(page, undefined);

    await expect(field(page)).toHaveCount(0);
    expect(errors).toEqual([]);
  });
});
