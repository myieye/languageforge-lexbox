import {expect, test, type Page} from '@playwright/test';
import {AllomorphKind} from '$lib/dotnet-types/generated-types/MiniLcm/Models/AllomorphKind';
import type {IAllomorph} from '$lib/dotnet-types/generated-types/MiniLcm/Models/IAllomorph';
import type {INewAllomorphType} from '$lib/dotnet-types/generated-types/MiniLcm/Models/INewAllomorphType';
import {NewAllomorphProblem} from '$lib/dotnet-types/generated-types/MiniLcm/Models/NewAllomorphProblem';
import {MorphTypeKind} from '$lib/dotnet-types/generated-types/MiniLcm/Models/MorphTypeKind';
import {ViewBase} from '$lib/dotnet-types/generated-types/MiniLcm/Models/ViewBase';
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

async function open(page: Page, forms: IAllomorph[] | undefined, morphType = MorphTypeKind.Prefix, newType?: INewAllomorphType) {
  const project = new DemoProjectPage(page);
  await project.goto();
  await selectView(page, /FieldWorks Classic/);
  await page.evaluate(async ({forms, entryId, otherEntryId, morphType, newType}) => {
    const {demoApi, setAllomorphs} = window.__PLAYWRIGHT_UTILS__;
    const [other] = await demoApi.getEntries(undefined);
    for (const [id, text] of [[entryId, 'allomain'], [otherEntryId, 'allonone']]) {
      await demoApi.createEntry({
        ...other, id, lexemeForm: {seh: text}, citationForm: {}, morphType, components: [], complexForms: [], variants: [], variantOf: [], senses: [],
      }, {} as Parameters<typeof demoApi.createEntry>[1]);
    }
    if (forms) await setAllomorphs(forms, newType);
  }, {forms, entryId, otherEntryId, morphType, newType});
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
    await expect(field(page).getByRole('list').locator('input, button, [role=textbox], [contenteditable]')).toHaveCount(0);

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
    await expect(field(page).getByRole('button', {name: 'Add allomorph'})).toBeVisible();
    await expect(field(page).getByRole('list')).toHaveCount(0);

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

  test('an entry opened from the reversal index has them above its subsenses, and one can be added there', async ({page}) => {
    await open(page, [allomorph('allomain', {isLexemeForm: true}), allomorph('im')], MorphTypeKind.Prefix, {morphType: MorphTypeKind.Prefix});
    await page.evaluate(async ({entryId}) => {
      const {demoApi} = window.__PLAYWRIGHT_UTILS__;
      const [parentId, childId] = [crypto.randomUUID(), crypto.randomUUID()];
      for (const [id, gloss, parentSenseId] of [[parentId, 'into'], [childId, 'inside', parentId]]) {
        await demoApi.createSense(entryId, {
          id, entryId, parentSenseId, gloss: {en: gloss}, definition: {}, semanticDomains: [], exampleSentences: [], pictures: [],
        });
      }
      demoApi.setReversalIndexes({en: [{id: 'into', text: 'into', senseIds: [parentId]}]});
    }, {entryId});
    await page.getByRole('button', {name: 'Reversal index', exact: true}).click();
    await page.locator('[data-reversal-id="into"]').getByRole('link').click();

    const senses = page.getByRole('heading', {level: 2, name: /^Sense \d/});
    await expect(senses).toHaveText(['Sense 1', 'Sense 1.1'], {useInnerText: true});
    const lines = field(page).getByRole('list', {name: 'Allomorphs'}).getByRole('listitem');
    await expect(lines).toHaveText(/^\s*im-\s*$/);
    const [shown, sense] = await Promise.all([field(page).boundingBox(), senses.first().boundingBox()]);
    expect(sense!.y).toBeGreaterThanOrEqual(shown!.y + shown!.height);

    await field(page).getByRole('button', {name: 'Add allomorph', exact: true}).click();
    await page.getByRole('dialog').getByRole('textbox').first().fill('ir');
    await page.getByRole('dialog').getByRole('button', {name: 'Add allomorph'}).click();
    await expect(lines).toHaveText([/^\s*im-\s*$/, /^\s*ir-\s*$/]);
    await expect(senses).toHaveText(['Sense 1', 'Sense 1.1'], {useInnerText: true});
    await expect(page).toHaveURL(/\/reversal/);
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

test.describe('Adding an allomorph', () => {
  function addButton(page: Page) {
    return field(page).getByRole('button', {name: 'Add allomorph'});
  }

  function dialog(page: Page) {
    return page.getByRole('dialog', {name: 'Add allomorph'});
  }

  function formInput(page: Page, writingSystem = 'Sen') {
    return dialog(page).getByRole('textbox', {name: `Allomorph ${writingSystem}`, exact: true});
  }

  function submit(page: Page) {
    return dialog(page).getByRole('button', {name: 'Add allomorph'}).click();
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
    await expect(dialog(page)).toContainText('can only be changed or removed in FieldWorks Classic');
    await page.keyboard.type('im-');
    await page.keyboard.press('Enter');

    await expect(dialog(page)).toHaveCount(0);
    await expect(field(page).getByRole('listitem')).toHaveText(/^\s*im-\s*$/);
    await expect(field(page).locator('[data-added]')).toHaveCount(1);
    await expect(addButton(page)).toBeFocused();
    expect(await saved(page)).toEqual([{form: {seh: 'im'}, morphType: MorphTypeKind.Prefix}]);
  });

  test('is not offered in a view whose fields of the word are all read-only', async ({page}) => {
    await open(page, [allomorph('im')]);
    await page.evaluate(async (base) => {
      const {addCustomView} = window.__PLAYWRIGHT_UTILS__;
      for (const [name, readOnly] of [['All locked', ['lexemeForm', 'citationForm']], ['One locked', ['lexemeForm']]] as const) {
        const entryFields = ['lexemeForm', 'citationForm'].map(fieldId => ({fieldId, isReadOnly: readOnly.some(id => id === fieldId)}));
        await addCustomView({id: crypto.randomUUID(), name, base, entryFields, senseFields: [], exampleFields: []});
      }
    }, ViewBase.FieldWorks);
    await selectView(page, /One locked/);
    await expect(addButton(page)).toBeVisible();
    await selectView(page, /All locked/);
    await expect(field(page).getByRole('listitem')).toHaveCount(1);
    await expect(addButton(page)).toHaveCount(0);
  });

  for (const [text, message] of [
    ['', 'Allomorph is required'],
    ['-', "can't be used this way"],
    ['-im', 'type "im-"'],
    ['[C]', 'needs an environment'],
    ['im', 'already has this form'],
    ['allomain', 'already has this form'],
  ]) {
    test(`says what is wrong with "${text}" and adds nothing`, async ({page}) => {
      await open(page, [allomorph('im')]);
      await addButton(page).click();
      await formInput(page).fill(text);
      await submit(page);
      await expect(dialog(page)).toContainText(message);
      expect(await saved(page)).toHaveLength(1);
    });
  }

  test('says that a writing system lacks its lexeme form and adds nothing', async ({page}) => {
    await open(page, [allomorph('im')]);
    await addButton(page).click();
    await formInput(page).fill('in');
    await formInput(page, 'Chw').fill('in');
    await submit(page);
    await expect(dialog(page)).toContainText('Fill in the lexeme form in this writing system first.');
    expect(await saved(page)).toHaveLength(1);
  });

  test('takes the type of the lexeme form', async ({page}) => {
    await open(page, [], MorphTypeKind.Root, {morphType: MorphTypeKind.BoundStem});
    await addButton(page).click();
    await formInput(page).fill('form');
    await expect(dialog(page).getByRole('combobox')).toHaveCount(0);
    await submit(page);

    await expect(field(page).getByRole('listitem')).toHaveText(/form\s+bound stem/);
    expect(await saved(page)).toEqual([{form: {seh: 'form'}, morphType: MorphTypeKind.BoundStem}]);
  });

  test('a refused save keeps the dialog and the text, and one that arrived is not added twice', async ({page}) => {
    await open(page, []);
    await page.evaluate(() => {
      const {demoApi} = window.__PLAYWRIGHT_UTILS__;
      const addAllomorph = demoApi.addAllomorph.bind(demoApi);
      let calls = 0;
      demoApi.addAllomorph = async (...args) => {
        if (++calls > 1) await addAllomorph(...args);
        throw new Error('refused');
      };
    });
    await addButton(page).click();
    await formInput(page).fill('im');
    await submit(page);
    await expect(page.getByText('refused').first()).toBeVisible();
    await expect(formInput(page)).toHaveValue('im');
    expect(await saved(page)).toEqual([]);

    await dialog(page).getByRole('button', {name: 'Add allomorph'}).click();
    await expect(dialog(page)).toHaveCount(0);
    await expect(field(page).getByRole('listitem')).toHaveCount(1);
    expect(await saved(page)).toHaveLength(1);
  });

  test('keeps the text after Escape and a reload, and Cancel discards it', async ({page}) => {
    await open(page, []);
    await addButton(page).click();
    await formInput(page).fill('unfinished');
    await page.keyboard.press('Escape');
    await expect(dialog(page)).toHaveCount(0);
    await page.getByRole('textbox', {name: 'Search'}).fill(''); // a reload would keep it
    await expect(page.getByRole('button', {name: 'Word A-Z'})).toBeVisible();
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

  test('a lost connection keeps the text, and trying again does not add it twice', async ({page}) => {
    await open(page, []);
    await page.evaluate(() => {
      const {demoApi} = window.__PLAYWRIGHT_UTILS__;
      const addAllomorph = demoApi.addAllomorph.bind(demoApi);
      demoApi.addAllomorph = async (...args) => {
        demoApi.addAllomorph = () => Promise.reject(new Error('The id is already in use'));
        await addAllomorph(...args);
        window.dispatchEvent(new Event('fwlite-connection-lost'));
        return new Promise(() => {});
      };
    });
    await addButton(page).click();
    await formInput(page).fill('im');
    await submit(page);
    const problem = dialog(page).getByText('The allomorph may not have been added');
    await expect(problem).toBeVisible();
    await expect(formInput(page)).toHaveValue('im');
    // The look for the earlier try can't work either
    await formInput(page).fill('');
    await submit(page);
    await expect(problem).toHaveCount(0);
    await formInput(page).fill('im');
    await submit(page);
    await expect(problem).toBeVisible();
    await expect(page.locator('[data-sonner-toast]')).toHaveCount(0);

    await page.evaluate(() => window.dispatchEvent(new Event('fwlite-connection-restored')));
    await submit(page);
    await expect(dialog(page)).toHaveCount(0);
    await expect(field(page).getByRole('listitem')).toHaveCount(1);
    expect(await saved(page)).toHaveLength(1);
  });

  for (const retryWith of ['im', 'in']) {
    test(`one that was added without an answer is not added twice: ${retryWith}`, async ({page}) => {
      await open(page, []);
      const getAllomorphs = await page.evaluateHandle(() => {
        const {demoApi} = window.__PLAYWRIGHT_UTILS__;
        const [addAllomorph, getAllomorphs] = [demoApi.addAllomorph.bind(demoApi), demoApi.getAllomorphs.bind(demoApi)];
        demoApi.addAllomorph = async (...args) => {
          demoApi.addAllomorph = () => Promise.reject(new Error('The id is already in use'));
          demoApi.getAllomorphs = () => Promise.reject(new Error('no answer'));
          await addAllomorph(...args);
          throw new Error('no answer');
        };
        return getAllomorphs;
      });
      await addButton(page).click();
      await formInput(page).fill('im');
      await submit(page);
      await expect(page.getByText('no answer').first()).toBeVisible();
      await page.evaluate(original => void (window.__PLAYWRIGHT_UTILS__.demoApi.getAllomorphs = original), getAllomorphs);

      await formInput(page).fill(retryWith);
      await submit(page);
      await expect(dialog(page)).toHaveCount(0);
      await expect(field(page).getByRole('listitem')).toHaveText(/^\s*im-\s*$/);
      expect((await saved(page)).map(({form}) => form)).toEqual([{seh: 'im'}]);
      await expect(page.getByText('Your first try was added after all')).toHaveCount(retryWith === 'im' ? 0 : 1);
      if (retryWith !== 'im') await expect(page.getByText('“im-” is in the list now, and “in-” was not added.')).toBeVisible();
    });
  }

  test('one that was added but maybe not saved is shown with the error', async ({page}) => {
    await open(page, []);
    await page.evaluate(() => {
      const {demoApi} = window.__PLAYWRIGHT_UTILS__;
      const addAllomorph = demoApi.addAllomorph.bind(demoApi);
      demoApi.addAllomorph = async (...args) => {
        await addAllomorph(...args);
        throw new Error('disk full');
      };
    });
    await addButton(page).click();
    await formInput(page).fill('im');
    await submit(page);
    await expect(dialog(page)).toHaveCount(0);
    await expect(field(page).getByRole('listitem')).toHaveCount(1);
    await expect(page.getByText('disk full').first()).toBeVisible();
  });

  test('is not offered when read-only', async ({page}) => {
    await open(page, [allomorph('im')]);
    await expect(addButton(page)).toBeVisible();
    await page.evaluate(() => window.__PLAYWRIGHT_UTILS__.setWrite(false));
    await expect(addButton(page)).toHaveCount(0);
    await expect(field(page).getByRole('listitem')).toHaveCount(1);
  });

  for (const [problem, message] of [
    [NewAllomorphProblem.LexemeFormHasConditions, 'only used in certain environments'],
    [NewAllomorphProblem.MorphType, 'this morph type have to be added in FieldWorks Classic'],
    [NewAllomorphProblem.NoLexemeForm, 'Fill in the lexeme form'],
  ] as const) {
    test(`says why it is not possible: ${problem}`, async ({page}) => {
      await open(page, [], MorphTypeKind.Prefix, {problem});
      await expect(field(page)).toContainText(message);
      await expect(addButton(page)).toHaveCount(0);
      await page.evaluate(() => window.__PLAYWRIGHT_UTILS__.setWrite(false));
      await expect(field(page)).toHaveCount(0);
    });
  }

  test('fits on a phone', async ({page}) => {
    await open(page, []);
    await page.setViewportSize({width: 390, height: 600});
    await addButton(page).click();
    await formInput(page).fill('im');
    const button = dialog(page).getByRole('button', {name: 'Add allomorph'});
    await expect(button).toBeInViewport({ratio: 1});
    await button.click();
    await expect(field(page).getByRole('listitem')).toHaveText(/im-/);
  });
});
