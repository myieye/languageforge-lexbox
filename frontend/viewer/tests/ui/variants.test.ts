import {expect, test, type Locator, type Page} from '@playwright/test';
import {MorphTypeKind} from '$lib/dotnet-types/generated-types/MiniLcm/Models/MorphTypeKind';
import {ViewBase} from '$lib/dotnet-types/generated-types/MiniLcm/Models/ViewBase';
import {UserProjectRole} from '$lib/dotnet-types/generated-types/LcmCrdt/UserProjectRole';
import type {IRichMultiString} from '$lib/dotnet-types/i-multi-string';
import {DemoProjectPage} from './demo-project.page';

const dialectalType = '024b62c9-93b3-41a0-ab19-587a0030219a';
const pluralType = 'a32f1d1c-4832-46a2-9732-c2276d6547e8';
const unknownType = '00000000-0000-0000-0000-0000000000ff';
const newType = '00000000-0000-0000-0000-0000000000ee';
const unspecified = '3942addb-99fd-43e9-ab7d-99025ceb0d4e';
const freeType = '4343b1ef-b54f-4fa4-9998-271319a6d74c';
const spelling = '0c4663b3-4d9a-47af-b9a1-c8565d8112ed';

const addVariant = 'Link a variant';
const addVariantOf = 'Link a main word';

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
    const nounId = crypto.randomUUID();
    const senses = ['first', 'second'].map((gloss, i) => (
      {id: senseIds[i], entryId: main.id, gloss: {en: gloss}, definition: {}, semanticDomains: [], exampleSentences: [], pictures: [],
        partOfSpeechId: nounId, partOfSpeech: {id: nounId, name: {en: 'Noun'}, predefined: false}}));
    function link(variant: typeof main, mainSenseId?: string) {
      return {
        id: crypto.randomUUID(), variantEntryId: variant.id, variantHeadword: variant.lexemeForm.seh,
        mainEntryId: main.id, mainSenseId, mainHeadword: main.lexemeForm.seh,
      };
    }
    const links = [
      {...link(plural, senseIds[1]), types: [{id: pluralType}], hideMinorEntry: false, comment: {} as IRichMultiString},
      {...link(dialect), types: [{id: dialectalType}, {id: unknownType}], hideMinorEntry: true,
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

async function useCustomView(page: Page, entryFields: string[], readOnly: string[] = []) {
  await page.evaluate(({base, entryFields, readOnly}) => window.__PLAYWRIGHT_UTILS__.addCustomView({
    id: crypto.randomUUID(), name: 'Saved before variants', base,
    entryFields: entryFields.map(fieldId => ({fieldId, ...(readOnly.includes(fieldId) && {isReadOnly: true})})), senseFields: [{fieldId: 'gloss'}], exampleFields: [],
  }), {base: ViewBase.FwLite, entryFields, readOnly});
  await page.getByRole('button').filter({has: page.locator('.i-mdi-layers')}).first().click();
  await page.getByRole('radio', {name: 'Saved before variants (Lite)'}).click();
  await page.keyboard.press('Escape');
}

function field(page: Page, id: 'variantOf' | 'variants') {
  return page.locator(`[data-field-id="${id}"]`);
}

async function pick(dialog: Locator, headword: string, meaning?: string) {
  await dialog.getByPlaceholder('Find word...').fill(headword);
  await dialog.getByRole('row', {name: headword}).first().click();
  if (meaning) await dialog.getByText(new RegExp(`·\\s*${meaning}$`)).click();
  await dialog.getByRole('button', {name: /^Select/}).click();
}

/** Adding a link waits in its check until the returned function is called */
async function holdTheCheck(page: Page) {
  await page.evaluate(() => {
    const api = window.__PLAYWRIGHT_UTILS__.demoApi;
    const original = api.getEntriesByIds.bind(api);
    const released = new Promise(resolve => window.addEventListener('release-check', resolve, {once: true}));
    api.getEntriesByIds = async ids => {
      await released;
      document.body.dataset.checked = 'true';
      return original(ids);
    };
  });
  return () => page.evaluate(() => void window.dispatchEvent(new Event('release-check')));
}

/** The links of an entry as stored, without ids */
async function storedLinks(page: Page, id: string, side: 'variantOf' | 'variants') {
  return page.evaluate(async ({id, side}) => {
    const entry = await window.__PLAYWRIGHT_UTILS__.demoApi.getEntry(id);
    return entry![side].map(({id: _, ...link}) => link);
  }, {id, side});
}

test.describe('Variants', () => {
  // On CI, WebKit takes 3 times as long as Chromium does locally: 25 seconds and more for the tests that use the dialog
  test.describe.configure({timeout: 60_000});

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
    await page.getByRole('menuitem', {name: 'Go to word'}).click();
    await expect(field(page, 'variantOf')).toContainText(`${seeded.main.headword} (2 · Noun · second)`);
    await expect(field(page, 'variantOf')).toContainText('Plural');
    await expect(field(page, 'variantOf').getByRole('button', {name: `${seeded.main.headword} (2 · Noun · second) Plural`, exact: true})).toBeVisible();
  });

  test('a variant is marked in the list, the heading and the preview, also when the view hides the fields', async ({page}) => {
    const {projectPage, seeded} = await open(page, {viewFields: ['lexemeForm']});
    await projectPage.selectEntryByFilter(seeded.dialect.headword);
    await expect(page.locator('[data-field-id="lexemeForm"]')).toBeVisible();
    await expect(field(page, 'variantOf')).toBeHidden();
    await expect(field(page, 'variants')).toBeHidden();
    await expect(projectPage.entriesList.selectedEntry.getByTestId('variant-badge')).toBeVisible();
    await expect(page.getByTestId('variant-of-line')).toHaveText(`Variant of ${seeded.main.headword} (Dialectal Variant)`);
    await expect(page.getByTestId('preview-variant-of')).toHaveText(`variant of ${seeded.main.headword} (Dialectal Variant)`);
    // It has no meanings, so its row says what it is
    await expect(projectPage.entriesList.selectedEntry).toContainText(`Variant of ${seeded.main.headword}`);
  });

  test('the line under the title opens the main word, and names every main word once', async ({page}) => {
    const {projectPage, seeded} = await open(page);
    await page.evaluate(async ({plural, free, senseId}) => {
      const api = window.__PLAYWRIGHT_UTILS__.demoApi;
      const entry = (await api.getEntry(plural))!;
      const [link] = entry.variantOf;
      await api.updateEntry(entry, {...entry, variantOf: [
        link,
        {...link, id: crypto.randomUUID(), mainSenseId: senseId, types: []},
        // has no headword in the default writing system
        {...link, id: crypto.randomUUID(), mainEntryId: free, mainSenseId: undefined, mainHeadword: undefined, types: []},
      ]});
    }, {plural: seeded.plural.id, free: seeded.free.id, senseId: seeded.senseIds[0]});
    await projectPage.selectEntryByFilter(seeded.plural.headword);
    const line = page.getByTestId('variant-of-line');
    await expect(line).toHaveText(`Variant of ${seeded.main.headword} (Plural); –`);

    await line.getByRole('link', {name: seeded.main.headword}).click();
    await expect(page.locator('header h2').filter({hasText: seeded.main.headword})).toBeVisible();
    await expect(line).toHaveCount(0);
  });

  test('a variant whose only meaning is empty says in the list what it is a variant of', async ({page}) => {
    const {projectPage, seeded} = await open(page);
    // Every word made in the New word dialog starts with a meaning
    await page.evaluate(async id => {
      const api = window.__PLAYWRIGHT_UTILS__.demoApi;
      await api.createSense(id, {
        id: crypto.randomUUID(), entryId: id, gloss: {}, definition: {}, partOfSpeechId: undefined, semanticDomains: [], exampleSentences: [], pictures: [],
      });
    }, seeded.plural.id);
    await projectPage.selectEntryByFilter(seeded.plural.headword);
    const row = projectPage.entriesList.selectedEntry;
    await expect(row).toContainText(`Variant of ${seeded.main.headword}`);

    await page.evaluate(async id => {
      const api = window.__PLAYWRIGHT_UTILS__.demoApi;
      const entry = (await api.getEntry(id))!;
      await api.updateEntry(entry, {...entry, senses: [{...entry.senses[0], gloss: {en: 'a meaning of its own'}}]});
    }, seeded.plural.id);
    await expect(row).toContainText('a meaning of its own');
    await expect(row).not.toContainText('Variant of');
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
    await page.getByRole('menuitem', {name: 'Delete word'}).click();
    const dialog = page.getByRole('alertdialog');
    await expect(dialog).toContainText(/It has variants: .*They won't be deleted, but they will no longer be linked to it\./);
    await expect(dialog).toContainText(seeded.dialect.headword);
    await expect(dialog).toContainText(seeded.plural.headword);
    await dialog.getByRole('button', {name: 'Don\'t delete'}).click();
    await expect(dialog).toBeHidden();
  });

  test('deleting a meaning warns about the variants of that meaning only', async ({page}) => {
    const {projectPage, seeded} = await open(page);
    await projectPage.selectEntryByFilter(seeded.main.headword);
    await page.locator('.i-mdi-trash-can').nth(1).click();
    const dialog = page.getByRole('alertdialog');
    await expect(dialog).toContainText(`It has variants: ${seeded.plural.headword}.`);
    await expect(dialog).not.toContainText(seeded.dialect.headword);
  });

  test('ticked types are added to what someone else changed on the link while the menu was open', async ({page}) => {
    const {projectPage, seeded} = await open(page);
    await projectPage.selectEntryByFilter(seeded.main.headword);
    const chip = field(page, 'variants').getByRole('button', {name: seeded.plural.headword});
    await chip.click();
    await page.getByRole('menuitemcheckbox', {name: 'Free Variant'}).click();
    await page.evaluate(async ({id, variantId, type}) => {
      const api = window.__PLAYWRIGHT_UTILS__.demoApi;
      const entry = (await api.getEntry(id))!;
      const variants = entry.variants.map(link => link.variantEntryId === variantId ? {...link, hideMinorEntry: true, types: [...link.types, {id: type}]} : link);
      await api.updateEntry(entry, {...entry, variants});
    }, {id: seeded.main.id, variantId: seeded.plural.id, type: spelling});
    await expect(chip).toContainText('Plural, Spelling Variant, Free Variant');
    await page.keyboard.press('Escape');
    await expect.poll(async () => (await storedLinks(page, seeded.plural.id, 'variantOf'))[0])
      .toMatchObject({hideMinorEntry: true, types: [{id: pluralType}, {id: spelling}, {id: freeType}]});
  });

  test('a type that arrives with a sync gets its name on the links that use it', async ({page}) => {
    const {projectPage, seeded} = await open(page);
    await projectPage.selectEntryByFilter(seeded.plural.headword);
    await expect(field(page, 'variantOf')).toContainText('Plural');
    await page.evaluate(async ({id, type}) => {
      const api = window.__PLAYWRIGHT_UTILS__.demoApi;
      await api.createVariantType({id: type, name: {en: 'Whispered'}});
      const entry = (await api.getEntry(id))!;
      await api.updateEntry(entry, {...entry, variantOf: entry.variantOf.map(link => ({...link, types: [{id: type}]}))});
    }, {id: seeded.plural.id, type: newType});
    await expect(field(page, 'variantOf')).toContainText('Whispered');
  });

  test('adding a variant links the picked word to this one, unspecified until a type is ticked', async ({page}) => {
    const {projectPage, seeded} = await open(page);
    await projectPage.selectEntryByFilter(seeded.main.headword);
    const before = await storedLinks(page, seeded.main.id, 'variants');
    const variants = field(page, 'variants');
    await variants.getByRole('button', {name: addVariant}).click();
    const dialog = page.getByRole('dialog', {name: 'Link a variant'});
    await expect(dialog).toHaveAccessibleDescription(`The word you select becomes a variant of ${seeded.main.headword}.`);
    await pick(dialog, seeded.free.headword);
    await expect(dialog).toBeHidden();

    const chip = variants.getByRole('button', {name: seeded.free.headword});
    await expect(chip).toContainText('Unspecified Variant');
    await expect.poll(() => storedLinks(page, seeded.main.id, 'variants')).toHaveLength(3);
    const stored = await storedLinks(page, seeded.main.id, 'variants');
    // The links that were there are untouched, whatever order they are shown in
    expect(stored.slice(0, 2)).toEqual(before);
    expect(stored[2]).toMatchObject({variantEntryId: seeded.free.id, mainEntryId: seeded.main.id, types: [{id: unspecified}]});
    expect(stored[2].mainSenseId).toBeUndefined();

    // The menu stays open while types are ticked, and each save arrives
    await chip.click();
    await page.getByRole('menuitemcheckbox', {name: 'Plural'}).click();
    await expect(chip).toContainText('Plural');
    await expect(chip).not.toContainText('Unspecified');
    await page.getByRole('menuitemcheckbox', {name: 'Spelling Variant'}).click();
    await expect(chip).toContainText('Plural, Spelling Variant');
    await expect(page.getByRole('menuitemcheckbox', {name: 'Plural'})).toBeChecked();
    await page.keyboard.press('Escape');
    await expect.poll(async () => (await storedLinks(page, seeded.free.id, 'variantOf'))[0].types)
      .toEqual([{id: pluralType}, {id: spelling}]);
  });

  test('in a project without variant types, a new link has none', async ({page}) => {
    const {projectPage, seeded} = await open(page);
    await page.evaluate(() => {
      (window.__PLAYWRIGHT_UTILS__.demoApi as unknown as {_variantTypes: unknown[]})._variantTypes = [];
    });
    await projectPage.selectEntryByFilter(seeded.free.headword);
    await field(page, 'variants').getByRole('button', {name: addVariant}).click();
    await pick(page.getByRole('dialog', {name: 'Link a variant'}), seeded.dialect.headword);
    await expect.poll(async () => (await storedLinks(page, seeded.free.id, 'variants')).map(link => link.types)).toEqual([[]]);
    expect(await page.evaluate(() => window.__PLAYWRIGHT_UTILS__.demoApi.getVariantTypes())).toEqual([]);
  });

  test('a word can be made a variant of one meaning, and a second link to the same word is separate', async ({page}) => {
    const {projectPage, seeded} = await open(page);
    await projectPage.selectEntryByFilter(seeded.free.headword);
    const variantOf = field(page, 'variantOf');
    await variantOf.getByRole('button', {name: addVariantOf}).click();
    const dialog = page.getByRole('dialog', {name: 'Link a main word'});
    await expect(dialog).toHaveAccessibleDescription(`${seeded.free.headword} becomes a variant of the word or meaning you select.`);
    await pick(dialog, seeded.main.headword, 'second');
    await expect(variantOf.getByRole('button', {name: `${seeded.main.headword} (2 · Noun · second)`})).toBeVisible();
    await expect.poll(async () => (await storedLinks(page, seeded.free.id, 'variantOf'))[0])
      .toMatchObject({variantEntryId: seeded.free.id, mainEntryId: seeded.main.id, mainSenseId: seeded.senseIds[1]});

    await variantOf.getByRole('button', {name: addVariantOf}).click();
    await pick(dialog, seeded.main.headword);
    await expect(dialog).toBeHidden();
    await expect.poll(async () => (await storedLinks(page, seeded.free.id, 'variantOf')).map(l => l.mainSenseId ?? null))
      .toEqual([seeded.senseIds[1], null]);
    await expect(page.getByTestId('preview-variant-of')).toHaveText(`variant of ${seeded.main.headword}`);

    // Removing the link to the whole word leaves the one to the meaning
    await variantOf.getByRole('button', {name: new RegExp(`^${seeded.main.headword}\\s+Unspecified`)}).click();
    await page.getByRole('menuitem', {name: 'Remove'}).click();
    await expect.poll(async () => (await storedLinks(page, seeded.free.id, 'variantOf')).map(l => l.mainSenseId ?? null))
      .toEqual([seeded.senseIds[1]]);
  });

  test('changing a type keeps what the screen doesn\'t show: other types, the comment and the hidden flag', async ({page}) => {
    const {projectPage, seeded} = await open(page);
    await projectPage.selectEntryByFilter(seeded.dialect.headword);
    const [before] = await storedLinks(page, seeded.dialect.id, 'variantOf');
    await field(page, 'variantOf').getByRole('button', {name: seeded.main.headword}).click();
    await page.getByRole('menuitemcheckbox', {name: 'Dialectal Variant'}).click();
    await page.getByRole('menuitemcheckbox', {name: 'Free Variant'}).click();
    await page.keyboard.press('Escape');
    await expect.poll(async () => (await storedLinks(page, seeded.dialect.id, 'variantOf'))[0])
      .toEqual({...before, types: [{id: unknownType}, {id: freeType}]});
    expect(before.hideMinorEntry).toBe(true);
    expect(before.comment).toHaveProperty('en');
  });

  /** free is a variant of dialect, which is a variant of main */
  async function openChain(page: Page) {
    const {projectPage, seeded} = await open(page);
    await page.evaluate(async ({freeId, dialectId}) => {
      const api = window.__PLAYWRIGHT_UTILS__.demoApi;
      const free = (await api.getEntry(freeId))!;
      await api.updateEntry(free, {...free, variantOf: [{id: crypto.randomUUID(), variantEntryId: freeId, mainEntryId: dialectId, types: [], hideMinorEntry: false, comment: {}}]});
    }, {freeId: seeded.free.id, dialectId: seeded.dialect.id});
    return {projectPage, seeded};
  }

  async function expectNextSaveWorks(page: Page, entryId: string) {
    const input = page.locator('[data-field-id="citationForm"]').getByRole('textbox').first();
    await input.fill('still saves');
    await input.press('Tab');
    await expect.poll(() => page.evaluate(async id => (await window.__PLAYWRIGHT_UTILS__.demoApi.getEntry(id))?.citationForm, entryId))
      .toMatchObject({seh: 'still saves'});
  }

  // Three tests, because opening all six dialogs in one takes WebKit in CI about a minute
  test('a link that would make a circle is refused in the dialog, and the next save still works', async ({page}) => {
    const {projectPage, seeded} = await openChain(page);
    await projectPage.selectEntryByFilter(seeded.main.headword);

    for (const [fieldId, button, dialogName] of [['variantOf', addVariantOf, 'Link a main word'], ['components', 'Link a component', 'Link a component']] as const) {
      await page.locator(`[data-field-id="${fieldId}"]`).getByRole('button', {name: button}).click();
      const dialog = page.getByRole('dialog', {name: dialogName});
      await pick(dialog, seeded.free.headword);
      await expect(dialog.getByRole('alert')).toContainText(`Can't link ${seeded.free.headword}, because it would make a circle`);
      await dialog.getByRole('button', {name: 'Cancel'}).click();
      await expect(page.locator(`[data-field-id="${fieldId}"]`)).not.toContainText(seeded.free.headword);
    }
    await expectNextSaveWorks(page, seeded.main.id);
  });

  test('the same circle is refused from its other end, and the next save still works', async ({page}) => {
    const {projectPage, seeded} = await openChain(page);
    // main can't be a variant or complex form of free
    await projectPage.selectEntryByFilter(seeded.free.headword);
    for (const [fieldId, button, dialogName] of [['variants', addVariant, 'Link a variant'], ['complexForms', 'Link a whole word', 'Link a whole word']] as const) {
      await page.locator(`[data-field-id="${fieldId}"]`).getByRole('button', {name: button}).click();
      const dialog = page.getByRole('dialog', {name: dialogName});
      await pick(dialog, seeded.main.headword);
      await expect(dialog.getByRole('alert')).toContainText(`Can't link ${seeded.main.headword}, because it would make a circle`);
      await dialog.getByRole('button', {name: 'Cancel'}).click();
    }
    await expectNextSaveWorks(page, seeded.free.id);
  });

  test("a word that is linked already or would make a circle of two can't be picked, and the next save still works", async ({page}) => {
    const {projectPage, seeded} = await openChain(page);
    await projectPage.selectEntryByFilter(seeded.main.headword);
    // A second link to the same word
    await field(page, 'variants').getByRole('button', {name: addVariant}).click();
    const variantDialog = page.getByRole('dialog', {name: 'Link a variant'});
    await variantDialog.getByPlaceholder('Find word...').fill(seeded.dialect.headword);
    const linkedRow = variantDialog.getByRole('row', {name: seeded.dialect.headword}).first();
    await expect(linkedRow).toContainText('Already linked');
    await linkedRow.click();
    await expect(variantDialog.getByRole('button', {name: /^Select/})).toBeDisabled();
    await variantDialog.getByRole('button', {name: 'Cancel'}).click();
    // Nor can the shorter circle
    await field(page, 'variantOf').getByRole('button', {name: addVariantOf}).click();
    const dialog = page.getByRole('dialog', {name: 'Link a main word'});
    await dialog.getByPlaceholder('Find word...').fill(seeded.dialect.headword);
    await expect(dialog.getByRole('row', {name: seeded.dialect.headword}).first()).toBeDisabled();
    await dialog.getByRole('button', {name: 'Cancel'}).click();
    await expectNextSaveWorks(page, seeded.main.id);
  });

  test('cancelling while the link is being checked adds nothing', async ({page}) => {
    const {projectPage, seeded} = await open(page);
    await projectPage.selectEntryByFilter(seeded.free.headword);
    const releaseCheck = await holdTheCheck(page);
    await field(page, 'variants').getByRole('button', {name: addVariant}).click();
    const dialog = page.getByRole('dialog', {name: 'Link a variant'});
    await pick(dialog, seeded.plural.headword);
    await expect(dialog.getByRole('button', {name: /^Select/})).toBeDisabled();
    await dialog.getByRole('button', {name: 'Cancel'}).click();
    await expect(dialog).toBeHidden();
    await releaseCheck();
    await expect(page.locator('body[data-checked]')).toBeAttached();
    await page.waitForTimeout(500);
    expect(await storedLinks(page, seeded.free.id, 'variants')).toEqual([]);
  });

  test('a link that is still being added when another word is opened goes to the word it was added to', async ({page}) => {
    const {projectPage, seeded} = await open(page);
    await projectPage.selectEntryByFilter(seeded.main.headword);
    await page.evaluate(() => {
      const api = window.__PLAYWRIGHT_UTILS__.demoApi;
      const original = api.getVariantTypes.bind(api);
      api.getVariantTypes = async () => {
        await new Promise(resolve => setTimeout(resolve, 1000));
        document.body.dataset.loaded = 'true';
        return original();
      };
    });
    await field(page, 'variants').getByRole('button', {name: addVariant}).click();
    const dialog = page.getByRole('dialog', {name: 'Link a variant'});
    await pick(dialog, seeded.free.headword);
    await expect(dialog).toBeHidden();
    await projectPage.selectEntryByFilter(seeded.dialect.headword);
    await expect(field(page, 'variantOf')).toContainText(seeded.main.headword);
    await expect(page.locator('body[data-loaded]')).toBeAttached();
    await expect.poll(async () => (await storedLinks(page, seeded.main.id, 'variants')).map(link => link.variantEntryId))
      .toContain(seeded.free.id);
    expect(await storedLinks(page, seeded.dialect.id, 'variants')).toEqual([]);
    await expect(field(page, 'variants')).not.toContainText(seeded.free.headword);
  });

  test('types ticked while the new link is still being saved are kept, and what someone else changed too', async ({page}) => {
    const {projectPage, seeded} = await open(page);
    await projectPage.selectEntryByFilter(seeded.free.headword);
    await page.evaluate(() => {
      const api = window.__PLAYWRIGHT_UTILS__.demoApi;
      const original = api.updateEntry.bind(api);
      window.name = '0';
      let release = () => {};
      const released = new Promise<void>(resolve => release = resolve);
      const editBySomeoneElse = async (id: string) => {
        const entry = (await api.getEntry(id))!;
        await original(entry, {...entry, citationForm: {seh: 'by someone else'}});
      };
      Object.assign(window, {release, editBySomeoneElse});
      let lastSave: Promise<unknown> = Promise.resolve();
      // As the backend does it: one save after the other, only what differs from "before" is written, and a link that exists isn't added again
      api.updateEntry = (before, after) => {
        window.name = String(Number(window.name) + 1);
        const save = lastSave.then(async () => {
          await released;
          const stored = (await api.getEntry(after.id))!;
          const variants = after.variants.map(link => {
            const isLink = (other: typeof link) => other.variantEntryId === link.variantEntryId;
            return before.variants.some(isLink) ? link : stored.variants.find(isLink) ?? link;
          });
          const citationForm = JSON.stringify(before.citationForm) === JSON.stringify(after.citationForm) ? stored.citationForm : after.citationForm;
          return original(before, {...after, variants, citationForm});
        });
        lastSave = save;
        return save;
      };
    });
    const variants = field(page, 'variants');
    await variants.getByRole('button', {name: addVariant}).click();
    await pick(page.getByRole('dialog', {name: 'Link a variant'}), seeded.dialect.headword);
    // The first save has begun, and ends only when this test lets it
    await expect.poll(() => page.evaluate(() => window.name)).toBe('1');
    await page.evaluate(id => (window as unknown as {editBySomeoneElse: (id: string) => Promise<void>}).editBySomeoneElse(id), seeded.free.id);
    await variants.getByRole('button', {name: seeded.dialect.headword}).click();
    await page.getByRole('menuitemcheckbox', {name: 'Plural'}).click();
    await page.keyboard.press('Escape');
    expect(await storedLinks(page, seeded.free.id, 'variants')).toEqual([]); // so the saves do overlap
    await expect.poll(() => page.evaluate(() => window.name)).toBe('2');
    await page.evaluate(() => (window as unknown as {release: () => void}).release());
    await expect.poll(async () => (await storedLinks(page, seeded.free.id, 'variants'))[0]?.types)
      .toEqual([{id: pluralType}]);
    await expect(variants.getByRole('button', {name: seeded.dialect.headword})).toContainText('Plural');
    await expect(page.locator('[data-field-id="citationForm"]').getByRole('textbox').first()).toHaveValue('by someone else');
  });

  for (const leave of ['going back to another word', 'hiding the page'] as const) {
    test(`types ticked in a menu that is still open are saved when ${leave}`, async ({page}) => {
      const {projectPage, seeded} = await open(page);
      await projectPage.selectEntryByFilter(seeded.dialect.headword);
      await field(page, 'variantOf').getByRole('button', {name: seeded.main.headword}).click();
      await page.getByRole('menuitem', {name: 'Go to word'}).click();
      const chip = field(page, 'variants').getByRole('button', {name: seeded.plural.headword});
      await chip.click();
      await page.getByRole('menuitemcheckbox', {name: 'Free Variant'}).click();
      await expect(chip).toContainText('Plural, Free Variant');
      expect((await storedLinks(page, seeded.plural.id, 'variantOf'))[0].types).toHaveLength(1);

      if (leave === 'hiding the page') {
        await page.evaluate(() => {
          Object.defineProperty(document, 'visibilityState', {value: 'hidden', configurable: true});
          document.dispatchEvent(new Event('visibilitychange'));
        });
      } else {
        await page.goBack();
        await expect(field(page, 'variantOf')).toContainText(seeded.main.headword);
      }
      await expect.poll(async () => (await storedLinks(page, seeded.plural.id, 'variantOf'))[0].types)
        .toEqual([{id: pluralType}, {id: freeType}]);
    });
  }

  for (const id of ['variants', 'components'] as const) {
    test(`going back while a link in ${id} is being checked doesn't add it to the other word`, async ({page}) => {
      const {projectPage, seeded} = await open(page);
      await projectPage.selectEntryByFilter(seeded.plural.headword);
      await field(page, 'variantOf').getByRole('button', {name: seeded.main.headword}).click();
      await page.getByRole('menuitem', {name: 'Go to word'}).click();
      await expect(field(page, 'variants')).toContainText(seeded.plural.headword);
      const releaseCheck = await holdTheCheck(page);
      function readBoth() {
        return page.evaluate(ids => Promise.all(ids.map(id => window.__PLAYWRIGHT_UTILS__.demoApi.getEntry(id))), [seeded.main.id, seeded.plural.id]);
      }
      const stored = await readBoth();
      await page.locator(`[data-field-id="${id}"]`).getByRole('button', {name: id === 'variants' ? addVariant : 'Link a component'}).click();
      await pick(page.getByRole('dialog'), seeded.free.headword);
      await page.goBack();
      await releaseCheck();
      await expect(page.locator('body[data-checked]')).toBeAttached();
      await page.waitForTimeout(500);
      expect(await readBoth()).toEqual(stored);
      await expect(page.getByRole('dialog')).toBeHidden();
    });
  }

  test('a word or meaning that someone else deleted while the dialog was open is refused with a message', async ({page}) => {
    const {projectPage, seeded} = await open(page);
    await projectPage.selectEntryByFilter(seeded.free.headword);
    await field(page, 'variantOf').getByRole('button', {name: addVariantOf}).click();
    const dialog = page.getByRole('dialog', {name: 'Link a main word'});
    await dialog.getByPlaceholder('Find word...').fill(seeded.main.headword);
    await dialog.getByRole('row', {name: seeded.main.headword}).first().click();
    await dialog.getByText(/·\s*second$/).click();
    await page.evaluate(({id, senseId}) => window.__PLAYWRIGHT_UTILS__.demoApi.deleteSense(id, senseId), {id: seeded.main.id, senseId: seeded.senseIds[1]});
    await dialog.getByRole('button', {name: /^Select/}).click();
    await expect(dialog.getByRole('alert')).toHaveText(`Can't link ${seeded.main.headword} (2 · Noun · second), because it was deleted.`);

    await dialog.getByText('Word only').click();
    await page.evaluate(id => window.__PLAYWRIGHT_UTILS__.demoApi.deleteEntry(id), seeded.main.id);
    await dialog.getByRole('button', {name: /^Select/}).click();
    await expect(dialog.getByRole('alert')).toHaveText(`Can't link ${seeded.main.headword}, because it was deleted.`);
    await dialog.getByRole('button', {name: 'Cancel'}).click();
    expect(await storedLinks(page, seeded.free.id, 'variantOf')).toEqual([]);
  });

  test('on a phone a long type leaves room for the word, and the list of types shows that it goes on', async ({page}) => {
    await page.setViewportSize({width: 280, height: 740});
    const {projectPage, seeded} = await open(page);
    await projectPage.selectEntryByFilter(seeded.main.headword);
    const chip = field(page, 'variants').getByRole('button', {name: seeded.plural.headword});
    const [name, detail] = await chip.locator('span[title]').evaluateAll(spans => spans.map(({scrollWidth, clientWidth}) => ({scrollWidth, clientWidth})));
    expect(detail.scrollWidth).toBeGreaterThan(detail.clientWidth);
    expect(name.scrollWidth).toBe(name.clientWidth);

    await chip.click();
    const list = page.getByTestId('variant-types');
    await expect(list).toBeVisible();
    // The last row in sight is cut through its text
    const cut = await list.evaluate(list => {
      const rows = [...list.children].map(row => row as HTMLElement);
      return (list.clientHeight / rows[0].offsetHeight) % 1;
    });
    expect(cut).toBeGreaterThan(0.4);
    expect(cut).toBeLessThan(0.7);
  });

  test('a reader sees the links but can\'t change them', async ({page}) => {
    const {projectPage, seeded} = await open(page, {role: UserProjectRole.Observer});
    await page.evaluate(() => window.__PLAYWRIGHT_UTILS__.setWrite(false));
    await projectPage.selectEntryByFilter(seeded.main.headword);
    const variants = field(page, 'variants');
    await expect(variants.getByRole('button', {name: seeded.dialect.headword})).toBeVisible();
    await expect(variants.getByRole('button', {name: addVariant})).toHaveCount(0);
    await variants.getByRole('button', {name: seeded.dialect.headword}).click();
    await expect(page.getByRole('menuitem', {name: 'Go to word'})).toBeVisible();
    await expect(page.getByRole('menuitem', {name: 'Remove'})).toHaveCount(0);
    await expect(page.getByRole('menuitemcheckbox')).toHaveCount(0);
  });

  test('a view can show the links without letting them or their types be changed', async ({page}) => {
    const {projectPage, seeded} = await open(page);
    await useCustomView(page, ['lexemeForm', 'variantOf', 'variants'], ['variants']);
    await projectPage.selectEntryByFilter(seeded.main.headword);
    const variants = field(page, 'variants');
    await expect(variants.locator('button:has(.i-mdi-lock-outline)')).toBeVisible();
    await expect(variants.getByRole('button', {name: addVariant})).toHaveCount(0);
    await variants.getByRole('button', {name: seeded.dialect.headword}).click();
    await expect(page.getByRole('menuitem', {name: 'Go to Word'})).toBeVisible();
    await expect(page.getByRole('menuitem', {name: 'Remove'})).toHaveCount(0);
    await expect(page.getByRole('menuitemcheckbox')).toHaveCount(0);
    await page.keyboard.press('Escape');

    // The other direction isn't read-only here
    await projectPage.selectEntryByFilter(seeded.dialect.headword);
    await field(page, 'variantOf').getByRole('button', {name: seeded.main.headword}).click();
    await expect(page.getByRole('menuitemcheckbox').first()).toBeVisible();
  });
});
