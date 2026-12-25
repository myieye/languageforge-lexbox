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

async function open(page: Page, forms: IAllomorph[] | undefined, morphType = MorphTypeKind.Prefix) {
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
  }, {forms, entryId, otherEntryId, morphType});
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
    const list = field(page).getByRole('list');
    await expect(list.locator('input, button, [role=textbox], [contenteditable]')).toHaveCount(0);

    const [variants, shown, literalMeaning] = await Promise.all(['variants', 'allomorphs', 'literalMeaning']
      .map(id => page.locator(`[data-field-id="${id}"]`).boundingBox()));
    expect(shown!.y).toBeGreaterThanOrEqual(variants!.y + variants!.height);
    expect(literalMeaning!.y).toBeGreaterThanOrEqual(shown!.y + shown!.height);
  });

  test('has no list for an entry without alternate forms, and is hidden in the Lite view', async ({page}) => {
    const project = await open(page, allomorphs);
    await expect(field(page)).toBeVisible();

    await project.selectEntryByFilter('allonone');
    await expect(page.getByRole('heading', {name: 'allonone'})).toBeVisible();
    await expect(field(page).getByRole('button', {name: 'Allomorph'})).toBeVisible();
    await expect(field(page).getByRole('list')).toHaveCount(0);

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

test.describe('Adding an allomorph', () => {
  function addButton(page: Page) {
    return field(page).getByRole('button', {name: 'Allomorph'});
  }

  function dialog(page: Page) {
    return page.getByRole('dialog', {name: 'Add Allomorph'});
  }

  function formInput(page: Page) {
    return dialog(page).locator('input[data-ws="seh"]');
  }

  function submit(page: Page) {
    return dialog(page).getByRole('button', {name: 'Add Allomorph'}).click();
  }

  async function saved(page: Page) {
    const all = await page.evaluate(id => window.__PLAYWRIGHT_UTILS__.demoApi.getAllomorphs(id), entryId);
    return all.map(({form, morphType}) => ({form, morphType}));
  }

  test('by keyboard, and the marker is not stored', async ({page}) => {
    await open(page, []);
    await addButton(page).focus();
    await page.keyboard.press('Enter');
    await expect(formInput(page)).toBeFocused();
    await page.keyboard.type('im-');
    await page.keyboard.press('Enter');

    await expect(dialog(page)).toHaveCount(0);
    await expect(field(page).getByRole('listitem')).toHaveText(/^\s*im-\s*$/);
    await expect(addButton(page)).toBeFocused();
    expect(await saved(page)).toEqual([{form: {seh: 'im'}, morphType: MorphTypeKind.Prefix}]);
  });

  test('says what is wrong and adds nothing', async ({page}) => {
    await open(page, [allomorph('im')]);
    await addButton(page).click();
    await submit(page);
    await expect(dialog(page).getByRole('alert')).toHaveText('Allomorph is required');

    for (const [text, message] of [
      ['-', "can't be used this way"], ['-im', 'type "im-"'], ['im', 'already has this form'], ['allomain', 'already has this form'],
    ]) {
      await formInput(page).fill(text);
      await submit(page);
      await expect(dialog(page)).toContainText(message);
    }
    expect(await saved(page)).toHaveLength(1);
  });

  test('a half of a circumfix needs a morph type, which its marker picks', async ({page}) => {
    await open(page, [], MorphTypeKind.Circumfix);
    await addButton(page).click();
    await formInput(page).fill('ge');
    await submit(page);
    await expect(dialog(page).getByRole('alert')).toHaveText('Morph type is required');
    await formInput(page).fill('-t');
    await submit(page);

    await expect(dialog(page)).toHaveCount(0);
    expect(await saved(page)).toEqual([{form: {seh: 't'}, morphType: MorphTypeKind.Suffix}]);
  });

  test('a stem can be added with another type', async ({page}) => {
    await open(page, [], MorphTypeKind.Stem);
    await addButton(page).click();
    await formInput(page).fill('form');
    await dialog(page).getByRole('combobox').click();
    await page.getByRole('option', {name: 'bound stem'}).click();
    await submit(page);

    await expect(dialog(page)).toHaveCount(0);
    expect(await saved(page)).toEqual([{form: {seh: 'form'}, morphType: MorphTypeKind.BoundStem}]);
  });

  test('keeps the text after Escape and a reload, and Cancel discards it', async ({page}) => {
    await open(page, []);
    await addButton(page).click();
    await formInput(page).fill('unfinished');
    await page.keyboard.press('Escape');
    await expect(dialog(page)).toHaveCount(0);
    await page.getByRole('textbox', {name: 'Filter'}).fill(''); // a reload would keep it
    await expect(page.getByRole('button', {name: 'Headword'})).toBeVisible();
    await addButton(page).click();
    await expect(formInput(page)).toHaveValue('unfinished');
    await expect(dialog(page).getByRole('status')).toHaveText('Continuing your unfinished allomorph.');

    // with the dialog open
    await page.reload();
    await open(page, []);
    await addButton(page).click();
    await expect(formInput(page)).toHaveValue('unfinished');
    await dialog(page).getByRole('button', {name: 'Cancel'}).click();
    await addButton(page).click();
    await expect(formInput(page)).toHaveValue('');
    expect(await saved(page)).toEqual([]);
  });

  test('a refused save keeps the dialog and the text', async ({page}) => {
    await open(page, []);
    await page.evaluate(() => {
      const {demoApi} = window.__PLAYWRIGHT_UTILS__;
      const addAllomorph = demoApi.addAllomorph.bind(demoApi);
      demoApi.addAllomorph = () => {
        demoApi.addAllomorph = addAllomorph;
        return Promise.reject(new Error('refused'));
      };
    });
    await addButton(page).click();
    await formInput(page).fill('im');
    await submit(page);
    await expect(page.getByText('refused').first()).toBeVisible();
    await expect(formInput(page)).toHaveValue('im');

    await dialog(page).getByRole('button', {name: 'Add Allomorph'}).dispatchEvent('click');
    await expect(dialog(page)).toHaveCount(0);
    expect(await saved(page)).toHaveLength(1);
  });

  test('a lost answer does not add it twice', async ({page}) => {
    await open(page, []);
    await page.evaluate(() => {
      const {demoApi} = window.__PLAYWRIGHT_UTILS__;
      const addAllomorph = demoApi.addAllomorph.bind(demoApi);
      demoApi.addAllomorph = async (...args) => {
        demoApi.addAllomorph = addAllomorph;
        await addAllomorph(...args);
        window.dispatchEvent(new Event('fwlite-connection-lost'));
        return new Promise(() => undefined);
      };
    });
    await addButton(page).click();
    await formInput(page).fill('im');
    await submit(page);
    await expect(dialog(page).getByRole('alert')).toContainText('may not have been added');
    await expect(formInput(page)).toHaveValue('im');

    await page.evaluate(() => window.dispatchEvent(new Event('fwlite-connection-restored')));
    await submit(page);
    await expect(dialog(page)).toHaveCount(0);
    await expect(field(page).getByRole('listitem')).toHaveCount(1);
    expect(await saved(page)).toHaveLength(1);
  });

  test('is not offered when read-only', async ({page}) => {
    await open(page, [allomorph('im')]);
    await expect(addButton(page)).toBeVisible();
    await page.evaluate(() => window.__PLAYWRIGHT_UTILS__.setWrite(false));
    await expect(addButton(page)).toHaveCount(0);
    await expect(field(page).getByRole('listitem')).toHaveCount(1);
  });

  test('is not offered for an infix, which needs a position', async ({page}) => {
    await open(page, [allomorph('im')], MorphTypeKind.Infix);
    await expect(field(page).getByRole('listitem')).toHaveCount(1);
    await expect(addButton(page)).toHaveCount(0);
  });

  test('fits on a phone', async ({page}) => {
    await open(page, []);
    await page.setViewportSize({width: 390, height: 600});
    await addButton(page).click();
    await formInput(page).fill('im');
    const button = dialog(page).getByRole('button', {name: 'Add Allomorph'});
    await expect(button).toBeInViewport({ratio: 1});
    await button.click();
    await expect(field(page).getByRole('listitem')).toHaveText(/im-/);
  });
});
