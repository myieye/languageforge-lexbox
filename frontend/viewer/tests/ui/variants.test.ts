import {expect, test, type Page} from '@playwright/test';
import {MorphTypeKind} from '$lib/dotnet-types/generated-types/MiniLcm/Models/MorphTypeKind';
import {ViewBase} from '$lib/dotnet-types/generated-types/MiniLcm/Models/ViewBase';
import {UserProjectRole} from '$lib/dotnet-types/generated-types/LcmCrdt/UserProjectRole';
import type {IRichMultiString} from '$lib/dotnet-types/i-multi-string';
import {DemoProjectPage} from './demo-project.page';

const dialectalType = '024b62c9-93b3-41a0-ab19-587a0030219a';
const pluralType = 'a32f1d1c-4832-46a2-9732-c2276d6547e8';
const unknownType = '00000000-0000-0000-0000-0000000000ff';

type Seeded = {id: string; headword: string};
type SeededEntries = Record<'main' | 'dialect' | 'plural' | 'free', Seeded> & {senseIds: [string, string]};

/** main (two senses) has a dialect form of the whole entry and a plural of its 2nd sense; free isn't linked. */
async function seed(page: Page): Promise<SeededEntries> {
  return page.evaluate(async ({morphType, dialectalType, pluralType, unknownType}) => {
    const api = window.__PLAYWRIGHT_UTILS__.demoApi;
    const suffix = crypto.randomUUID().slice(0, 6);
    function blank(name: string) {
      return {
        id: crypto.randomUUID(), lexemeForm: {seh: `${name}${suffix}`}, citationForm: {}, senses: [], note: {}, literalMeaning: {},
        morphType, components: [], complexForms: [], complexFormTypes: [], variantOf: [], variants: [], publishIn: [], homographNumber: 0,
      };
    }
    const options = {includeComplexFormsAndComponents: true, autoAddMainPublication: false};
    const main = blank('vmain'), dialect = blank('vdial'), plural = blank('vplur'), free = blank('vfree');
    const senseIds: [string, string] = [crypto.randomUUID(), crypto.randomUUID()];
    const senses = ['first', 'second'].map((gloss, i) => (
      {id: senseIds[i], entryId: main.id, gloss: {en: gloss}, definition: {}, partOfSpeechId: undefined, semanticDomains: [], exampleSentences: [], pictures: []}));
    function link(variant: typeof main, mainSenseId?: string) {
      return {
        id: crypto.randomUUID(), variantEntryId: variant.id, variantHeadword: variant.lexemeForm.seh,
        mainEntryId: main.id, mainSenseId, mainHeadword: main.lexemeForm.seh,
      };
    }
    const links = [
      {...link(plural, senseIds[1]), types: [{id: pluralType, order: 1}], hideMinorEntry: false, comment: {} as IRichMultiString},
      {...link(dialect), types: [{id: dialectalType, order: 1}, {id: unknownType, order: 2}], hideMinorEntry: true,
        comment: {en: {spans: [{text: 'only in the north', ws: 'en'}]}} as IRichMultiString},
    ];
    await api.createEntry({...main, senses}, options);
    for (const entry of [dialect, plural, free]) await api.createEntry(entry, options);
    // Saved from the main entry, so the demo writes the variants' side
    await api.updateEntry({...main, senses}, {...main, senses, variants: links});
    function seeded(entry: typeof main) {
      return {id: entry.id, headword: entry.lexemeForm.seh};
    }
    return {main: seeded(main), dialect: seeded(dialect), plural: seeded(plural), free: seeded(free), senseIds};
  }, {morphType: MorphTypeKind.Stem, dialectalType, pluralType, unknownType});
}

async function open(page: Page, {role, viewFields}: {role?: UserProjectRole; viewFields?: string[]} = {}) {
  const projectPage = new DemoProjectPage(page);
  await projectPage.goto();
  const seeded = await seed(page);
  if (role) await page.evaluate((role) => window.__PLAYWRIGHT_UTILS__.setProjectRole(role), role);
  if (viewFields) await useCustomView(page, viewFields);
  return {projectPage, seeded};
}

async function useCustomView(page: Page, entryFields: string[]) {
  await page.evaluate(({base, entryFields}) => window.__PLAYWRIGHT_UTILS__.addCustomView({
    id: crypto.randomUUID(), name: 'Saved before variants', base,
    entryFields: entryFields.map(fieldId => ({fieldId})), senseFields: [{fieldId: 'gloss'}], exampleFields: [],
  }), {base: ViewBase.FwLite, entryFields});
  await page.getByRole('button').filter({has: page.locator('.i-mdi-layers')}).first().click();
  await page.getByRole('radio', {name: 'Saved before variants (Lite)'}).click();
  await page.keyboard.press('Escape');
}

function field(page: Page, id: 'variantOf' | 'variants') {
  return page.locator(`[data-field-id="${id}"]`);
}

/** The links of an entry as stored, without ids */
async function storedLinks(page: Page, id: string, side: 'variantOf' | 'variants') {
  return page.evaluate(async ({id, side}) => {
    const entry = await window.__PLAYWRIGHT_UTILS__.demoApi.getEntry(id);
    return entry![side].map(({id: _, ...link}) => link);
  }, {id, side});
}

test.describe('Variants', () => {
  test('the main entry lists its variants with type and meaning, sorted, and each opens the variant', async ({page}) => {
    const {projectPage, seeded} = await open(page);
    await projectPage.selectEntryByFilter(seeded.main.headword);
    const chips = field(page, 'variants').getByRole('button').filter({hasText: /vdial|vplur/});
    await expect(chips).toHaveText([
      new RegExp(`^${seeded.dialect.headword}\\s+Dialectal Variant\\s*$`),
      new RegExp(`^${seeded.plural.headword}\\s+Plural, of meaning 2 · second\\s*$`),
    ]);
    await expect(page.getByTestId('variant-badge')).toHaveCount(0);

    await chips.nth(1).click();
    await page.getByRole('menuitem', {name: 'Go to Word'}).click();
    await expect(field(page, 'variantOf')).toContainText(`${seeded.main.headword} (2 · second)`);
    await expect(field(page, 'variantOf')).toContainText('Plural');
  });

  test('a variant is marked in the list, the heading and the preview, also when the view hides the fields', async ({page}) => {
    const {projectPage, seeded} = await open(page, {viewFields: ['lexemeForm']});
    await projectPage.selectEntryByFilter(seeded.dialect.headword);
    await expect(page.locator('[data-field-id="lexemeForm"]')).toBeVisible();
    await expect(field(page, 'variantOf')).toBeHidden();
    await expect(field(page, 'variants')).toBeHidden();
    await expect(page.getByTestId('variant-badge')).toHaveCount(2);
    await expect(page.getByTestId('variant-badge').first()).toBeVisible();
    await expect(page.getByTestId('preview-variant-of')).toHaveText(`variant of ${seeded.main.headword} (Dialectal Variant)`);
    // It has no meanings, so its row says what it is
    await expect(projectPage.entriesList.selectedEntry).toContainText(`Variant of ${seeded.main.headword}`);
  });

  test('saving with the variant fields hidden keeps the links', async ({page}) => {
    const {projectPage, seeded} = await open(page, {viewFields: ['lexemeForm', 'citationForm']});
    const mainBefore = await storedLinks(page, seeded.main.id, 'variants');
    const dialectBefore = await storedLinks(page, seeded.dialect.id, 'variantOf');
    expect(mainBefore).toHaveLength(2);
    for (const entry of [seeded.main, seeded.dialect]) {
      await projectPage.selectEntryByFilter(entry.headword);
      const input = page.locator('[data-field-id="citationForm"]').getByRole('textbox').first();
      await input.fill('changed');
      await input.press('Tab');
      await expect.poll(() => page.evaluate(async id => (await window.__PLAYWRIGHT_UTILS__.demoApi.getEntry(id))?.citationForm, entry.id))
        .toMatchObject({seh: 'changed'});
      await page.evaluate(async id => {
        const api = window.__PLAYWRIGHT_UTILS__.demoApi;
        const entry = (await api.getEntry(id))!;
        await api.updateEntry(entry, {...entry, citationForm: {}});
      }, entry.id);
    }
    expect(await storedLinks(page, seeded.main.id, 'variants')).toEqual(mainBefore);
    expect(await storedLinks(page, seeded.dialect.id, 'variantOf')).toEqual(dialectBefore);
  });

  test('deleting warns about the links that go with it', async ({page}) => {
    const {projectPage, seeded} = await open(page);
    await projectPage.selectEntryByFilter(seeded.main.headword);
    await projectPage.entriesList.entryRows.filter({hasText: seeded.main.headword}).first().click({button: 'right'});
    await page.getByRole('menuitem', {name: 'Delete Word'}).click();
    const dialog = page.getByRole('alertdialog');
    await expect(dialog).toContainText(/It has variants: .*They won't be deleted, but they will no longer be linked to it\./);
    await expect(dialog).toContainText(seeded.dialect.headword);
    await expect(dialog).toContainText(seeded.plural.headword);
    await dialog.getByRole('button', {name: 'Don\'t delete'}).click();
    await expect(dialog).toBeHidden();
  });

  test('a reader sees the links but can\'t change them', async ({page}) => {
    const {projectPage, seeded} = await open(page, {role: UserProjectRole.Observer});
    await page.evaluate(() => window.__PLAYWRIGHT_UTILS__.setWrite(false));
    await projectPage.selectEntryByFilter(seeded.main.headword);
    const variants = field(page, 'variants');
    await expect(variants.getByRole('button', {name: seeded.dialect.headword})).toBeVisible();
    await expect(variants.getByRole('button', {name: 'Variant', exact: true})).toHaveCount(0);
    await variants.getByRole('button', {name: seeded.dialect.headword}).click();
    await expect(page.getByRole('menuitem', {name: 'Go to Word'})).toBeVisible();
    await expect(page.getByRole('menuitem', {name: 'Remove'})).toHaveCount(0);
    await expect(page.getByRole('menuitemcheckbox')).toHaveCount(0);
  });
});
