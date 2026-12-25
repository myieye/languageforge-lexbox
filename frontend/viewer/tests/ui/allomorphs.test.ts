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
  allomorph('im', {environments: [{id: crypto.randomUUID(), text: '/ _ [Labial]'}, {id: crypto.randomUUID(), text: '/ _ m'}]}),
  allomorph('', {environments: [{id: crypto.randomUUID(), text: ''}]}),
  allomorph('', {kind: AllomorphKind.AffixProcess}),
  allomorph('a', {morphType: MorphTypeKind.Suffix}),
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
        ...other, id, lexemeForm: {seh: text}, citationForm: {}, morphType, components: [], complexForms: [], variants: [], variantOf: [], senses: [],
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
      /^\s*im-\s+\/ _ \[Labial\]\s*\/ _ m\s*$/,
      /^\s*\(no form\)\s*$/,
      /^\s*Affix process\s*$/,
      /^\s*-a\s+suffix\s*$/,
    ]);
    await expect(field(page).locator('input, button, [role=textbox], [contenteditable]')).toHaveCount(0);

    const [variants, shown, literalMeaning] = await Promise.all(['variants', 'allomorphs', 'literalMeaning']
      .map(id => page.locator(`[data-field-id="${id}"]`).boundingBox()));
    expect(shown!.y).toBeGreaterThanOrEqual(variants!.y + variants!.height);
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

  test('is not asked for in a Lite project', async ({page}) => {
    const errors: string[] = [];
    page.on('pageerror', e => errors.push(e.message));
    await open(page, undefined);

    await expect(field(page)).toHaveCount(0);
    expect(errors).toEqual([]);
  });
});
