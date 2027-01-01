import {expect, test, type Locator, type Page} from '@playwright/test';
import type {ICustomView} from '$lib/dotnet-types/generated-types/MiniLcm/Models/ICustomView';
import {ViewBase} from '$lib/dotnet-types/generated-types/MiniLcm/Models/ViewBase';
import {UserProjectRole} from '$lib/dotnet-types/generated-types/LcmCrdt/UserProjectRole';
import {DemoProjectPage} from './demo-project.page';

const EDITABLE = [
  'input:not([readonly]):not([disabled]):not([type=file])',
  '[contenteditable=true]',
  '[role=combobox]',
  // the lock, a menu that only opens and downloads, playing and following a link are fine; these write
  'button:has(.i-mdi-plus)', 'button:has(.i-mdi-pencil)', 'button:has(.i-mdi-delete)', 'button:has(.i-mdi-microphone)',
].join(', ');

/** Opens a word in a view that has every field, read-only where `readOnly` says so */
async function openWord(page: Page, readOnly: (fieldId: string) => boolean): Promise<{entryId: string, fieldIds: string[]}> {
  const projectPage = new DemoProjectPage(page);
  await projectPage.goto();
  const {id: entryId} = await projectPage.api.createEntryWithForms({seh: '0000'});
  await page.evaluate(async (entryId) => {
    const {demoApi: api} = window.__PLAYWRIGHT_UTILS__;
    const senseId = crypto.randomUUID();
    await api.createSense(entryId, {
      id: senseId, entryId, gloss: {en: 'my gloss'}, definition: {}, semanticDomains: [], exampleSentences: [], pictures: [],
    });
    await api.createExampleSentence(entryId, senseId, {
      id: crypto.randomUUID(), senseId, translations: [], reference: {spans: []}, sentence: {seh: {spans: [{text: 'my sentence', ws: 'seh'}]}},
    });
  }, entryId);
  await projectPage.entriesList.entryRows.filter({hasText: '0000'}).click();

  // Classic shows every field there is, so a new one is tested here without being listed
  await selectView(page, 'FieldWorks Classic');
  await expect(page.locator('[data-field-id="publishIn"]')).toBeVisible();
  const fieldIds = await page.locator('[data-field-id]:visible').evaluateAll(fields =>
    [...new Set(fields.map(field => field.getAttribute('data-field-id')!))]);
  expect(fieldIds.length).toBeGreaterThanOrEqual(17);

  const fields = fieldIds.map(fieldId => ({fieldId, isReadOnly: readOnly(fieldId)}));
  await page.evaluate(({fields, base}) => window.__PLAYWRIGHT_UTILS__.addCustomView({
    id: crypto.randomUUID(), name: 'Test view', base, entryFields: fields, senseFields: fields, exampleFields: fields,
  }), {fields, base: ViewBase.FwLite});
  await selectView(page, 'Test view');
  return {entryId, fieldIds};
}

async function choose(form: Locator, field: string, choice: 'Can be edited' | 'Read-only') {
  await form.getByRole('button', {name: `${field}: `}).click();
  await expect(form.page().getByRole('option')).toHaveText(['Can be edited', 'Read-only']);
  await form.page().getByRole('option', {name: choice}).click();
}

async function selectView(page: Page, name: string) {
  await page.locator('button:has(.i-mdi-layers)').first().click();
  await page.getByRole('radio', {name}).click();
  await page.keyboard.press('Escape');
  await expect(page.getByRole('radio', {name})).toBeHidden();
}

test('every field can be made read-only, and says why', async ({page}) => {
  const {fieldIds} = await openWord(page, () => true);
  for (const fieldId of fieldIds) {
    const field = page.locator(`[data-field-id="${fieldId}"]`);
    await expect(field.first(), fieldId).toBeVisible();
    await expect(field.locator(EDITABLE), fieldId).toHaveCount(0);
    // The morph type of an existing word can't be changed in any view, so the view isn't the reason
    if (fieldId !== 'morphType') await expect(field.locator('button:has(.i-mdi-lock-outline)').first(), fieldId).toBeVisible();
  }
  // Nothing of a meaning or an example can be changed, so they can't be added, moved or deleted either
  await expect(page.getByRole('button', {name: /Add (meaning|example)/i})).toHaveCount(0);

  await page.locator('[data-field-id="gloss"] button:has(.i-mdi-lock-outline)').click();
  await expect(page.getByText('The view "Test view" shows this field')).toBeVisible();
});

test('the same fields can be edited when the view says nothing', async ({page}) => {
  const {fieldIds} = await openWord(page, () => false);
  for (const fieldId of fieldIds.filter(id => id !== 'morphType')) {
    await expect(page.locator(`[data-field-id="${fieldId}"]`).locator(EDITABLE).first(), fieldId).toBeVisible();
  }
  await expect(page.locator('button:has(.i-mdi-lock-outline)')).toHaveCount(0);
  for (const name of ['Add meaning', 'Add example']) await expect(page.getByRole('button', {name}).first()).toBeVisible();
});

test('another field can still be edited, and a new meaning can have a read-only field', async ({page}) => {
  const {entryId} = await openWord(page, id => id === 'gloss' || id === 'lexemeForm');
  await page.locator('[data-field-id="citationForm"] input').first().fill('changed');
  await page.keyboard.press('Tab');
  await expect.poll(() => page.evaluate(async id =>
    Object.values((await window.__PLAYWRIGHT_UTILS__.demoApi.getEntry(id))!.citationForm), entryId)).toContain('changed');

  await page.getByRole('button', {name: 'Add Meaning'}).click();
  const dialog = page.getByRole('dialog');
  await dialog.locator('[data-field-id="gloss"] input').first().fill('new gloss');
  await expect(dialog.locator('button:has(.i-mdi-lock-outline)')).toHaveCount(0);
  await dialog.getByRole('button', {name: 'Add Meaning'}).click();
  await expect(page.locator('[data-field-id="gloss"] input[readonly]').and(page.locator(':visible')).first()).toBeVisible();
  await expect.poll(() => page.evaluate(async id =>
    (await window.__PLAYWRIGHT_UTILS__.demoApi.getEntry(id))!.senses.length, entryId)).toBe(2);
});

// A test per field and view, because changing views takes long in WebKit on CI
for (const [fieldId, text] of [['lexemeForm', 'typed word'], ['note', 'typed note']]) {
  test(`what is being typed in ${fieldId} is saved when another view makes it read-only`, async ({page}) => {
    const {entryId} = await openWord(page, id => id === 'lexemeForm' || id === 'note');
    await selectView(page, 'FieldWorks Classic');
    const saved = () => page.evaluate(async id => JSON.stringify(await window.__PLAYWRIGHT_UTILS__.demoApi.getEntry(id)), entryId);

    await page.locator(`[data-field-id="${fieldId}"] :is(input, [contenteditable])`).first().click();
    await page.keyboard.type(text);
    // The view changes while the field still has the focus, as when a manager's edit arrives
    expect(await saved()).not.toContain(text);
    await page.evaluate(() => [...document.querySelectorAll<HTMLElement>('button')].find(b => b.querySelector('.i-mdi-layers'))!.click());
    await page.getByRole('radio', {name: 'Test view'}).evaluate((radio: HTMLElement) => radio.click());
    await expect(page.locator('[data-field-id="lexemeForm"] input[readonly]').first()).toBeVisible();
    await page.keyboard.press('Escape');
    await expect.poll(saved).toContain(text);
  });

  for (const [change, view] of [['makes it read-only', 'Test view'], ['hides it', 'Without them']]) {
    test(`what is being typed in ${fieldId} is saved when another view ${change}, without a blur or change event`, async ({page}) => {
      const {entryId} = await openWord(page, id => id === 'lexemeForm' || id === 'note');
      await page.evaluate(base => window.__PLAYWRIGHT_UTILS__.addCustomView({
        id: crypto.randomUUID(), name: 'Without them', base,
        entryFields: [{fieldId: 'citationForm'}], senseFields: [{fieldId: 'gloss'}], exampleFields: [],
      }), ViewBase.FwLite);
      const saved = () => page.evaluate(async id => JSON.stringify(await window.__PLAYWRIGHT_UTILS__.demoApi.getEntry(id)), entryId);
      // WebKit doesn't always send them when a focused field is taken away
      await page.evaluate(() => ['blur', 'focusout', 'change'].forEach(type => window.addEventListener(type, (event) => {
        if (event.target instanceof HTMLElement && event.target.matches('[data-field-id] :is(input, .ProseMirror)')) event.stopImmediatePropagation();
      }, true)));

      await selectView(page, 'FieldWorks Classic');
      await page.locator(`[data-field-id="${fieldId}"] :is(input, [contenteditable])`).first().click();
      await page.keyboard.type(text);
      expect(await saved()).not.toContain(text);
      await selectView(page, view);
      await expect.poll(saved).toContain(text);
    });
  }
}

test('a link in a read-only field can be followed but not removed', async ({page}) => {
  const {entryId} = await openWord(page, id => id !== 'citationForm');
  await page.evaluate(async entryId => {
    const {demoApi: api} = window.__PLAYWRIGHT_UTILS__;
    const entry = (await api.getEntry(entryId))!;
    const complexForm = {...entry, id: crypto.randomUUID(), lexemeForm: {seh: 'linkedword'}, citationForm: {}, senses: [], components: [], complexForms: []};
    await api.createEntry(complexForm, {includeComplexFormsAndComponents: true, autoAddMainPublication: false});
    await api.updateEntry(entry, {...entry, complexForms: [{
      id: crypto.randomUUID(), complexFormEntryId: complexForm.id, complexFormHeadword: 'linkedword', componentEntryId: entryId, componentHeadword: '0000',
    }]});
  }, entryId);
  const field = page.locator('[data-field-id="complexForms"]:visible').first();
  await field.getByRole('button', {name: 'linkedword'}).click();
  const items = page.getByRole('menu').first().getByRole('menuitem');
  await expect(items.filter({hasText: /Go to/})).toBeVisible();
  // Closed menus hide what they can do, so each menu in a field has to be opened to be sure
  await expect(items.filter({hasText: /Remove|Move/})).toHaveCount(0);
});

test('a new word can be added when its fields are read-only', async ({page}) => {
  await openWord(page, () => true);
  await page.getByRole('button', {name: /new (entry|word)/i}).first().click();
  const dialog = page.getByRole('dialog');
  await dialog.locator('[data-field-id="lexemeForm"] input').first().fill('brandnew');
  await dialog.locator('[data-field-id="gloss"] input').first().fill('its gloss');
  await expect(dialog.locator('button:has(.i-mdi-lock-outline)')).toHaveCount(0);
  await dialog.getByRole('button', {name: /Create Entry|Add Word/}).click();
  await expect(dialog).toBeHidden();
  await expect.poll(() => page.evaluate(async () => (await window.__PLAYWRIGHT_UTILS__.demoApi.searchEntries('brandnew')).map(e => e.senses[0]?.gloss.en)))
    .toEqual(['its gloss']);
});

test('a new example can have a read-only field', async ({page}) => {
  const {entryId} = await openWord(page, id => id === 'sentence');
  await page.getByRole('button', {name: 'Add Example'}).click();
  const dialog = page.getByRole('dialog');
  await dialog.locator('[data-field-id="sentence"] [contenteditable]').first().click();
  await page.keyboard.type('new sentence');
  await expect(dialog.locator('button:has(.i-mdi-lock-outline)')).toHaveCount(0);
  await dialog.getByRole('button', {name: 'Add Example'}).click();
  await expect(dialog).toBeHidden();
  await expect.poll(() => page.evaluate(async id =>
    (await window.__PLAYWRIGHT_UTILS__.demoApi.getEntry(id))!.senses[0].exampleSentences.length, entryId)).toBe(2);
  await expect(page.locator('[data-field-id="sentence"] [contenteditable=true]')).toHaveCount(0);
});

const addView = (page: Page, readOnly: {entry?: string[], sense?: string[], example?: string[]}) =>
  page.evaluate(async ({readOnly, base}) => {
    const fields = (ids: string[], marked: string[] = []) => ids.map(fieldId => ({fieldId, isReadOnly: marked.includes(fieldId)}));
    await window.__PLAYWRIGHT_UTILS__.addCustomView({
      id: crypto.randomUUID(), name: 'Test view', base,
      entryFields: fields(['lexemeForm', 'citationForm'], readOnly.entry),
      senseFields: fields(['gloss', 'definition'], readOnly.sense),
      exampleFields: fields(['sentence', 'translations'], readOnly.example),
    });
  }, {readOnly, base: ViewBase.FwLite});

/** Without a reload, which would forget the demo's views */
const goTo = (page: Page, name: string) => page.getByRole('button', {name}).first().click();

test('tasks for read-only fields are not offered, and a link to one says why', async ({page}) => {
  const projectPage = new DemoProjectPage(page);
  await projectPage.goto();
  await addView(page, {sense: ['gloss'], entry: ['lexemeForm']});
  await goTo(page, 'Tasks');
  await page.locator('[data-field-key="sense:gloss"]').click();
  await page.locator('[data-task-id="sense-no-gloss-en"]').click();
  await expect(projectPage.entriesList.entryRows.first()).toBeVisible();

  await goTo(page, 'Browse');
  await selectView(page, 'Test view');
  await page.goBack();
  await expect(page.getByText('The view "Test view" doesn\'t let you change this field.')).toBeVisible();
  await expect(projectPage.entriesList.entryRows).toHaveCount(0);

  await page.locator('p:has-text("Test view")').locator('..').getByRole('button', {name: 'Back to tasks'}).click();
  await expect(page.getByText('Fields that are read-only in the view "Test view" have no tasks here.')).toBeVisible();
  await expect(page.locator('[data-field-key="sense:definition"]')).toBeVisible();
  await expect(page.locator('[data-field-key="entry:lexemeForm,citationForm"]')).toBeVisible();
  await expect(page.locator('[data-field-key="sense:gloss"]')).toHaveCount(0);
  await expect(page.locator('[data-field-key="entry:lexemeForm"]')).toHaveCount(0);

  await goTo(page, 'Dashboard');
  await expect(page.locator('a[href*="sense-no-definition-en"]')).toBeVisible();
  await expect(page.locator('a[href*="sense-no-gloss-"]')).toHaveCount(0);
});

test('what a task shows beside its own field stays read-only, and so does the window that opens the word', async ({page}) => {
  const projectPage = new DemoProjectPage(page);
  await projectPage.goto();
  const {id: entryId} = await projectPage.api.createEntryWithForms({seh: '0000'});
  await page.evaluate(async (entryId) => {
    const {demoApi: api} = window.__PLAYWRIGHT_UTILS__;
    const senseId = crypto.randomUUID();
    await api.createSense(entryId, {id: senseId, entryId, definition: {}, gloss: {en: 'my gloss'}, semanticDomains: [], exampleSentences: [], pictures: []});
    await api.createExampleSentence(entryId, senseId, {
      id: crypto.randomUUID(), senseId, translations: [], reference: {spans: []}, sentence: {ny: {spans: [{text: 'Moni', ws: 'ny'}]}},
    });
    await api.createSense(entryId, {id: crypto.randomUUID(), entryId, definition: {}, gloss: {en: 'no example'}, semanticDomains: [], exampleSentences: [], pictures: []});
  }, entryId);
  await addView(page, {example: ['translations'], sense: ['gloss']});
  await selectView(page, 'Test view');
  await goTo(page, 'Tasks');
  await page.locator('[data-field-key="example-sentence:sentence"]').click();
  await page.locator('[data-task-id="example-sentence-seh"]').click();
  await projectPage.entriesList.entryRows.filter({hasText: '0000'}).click();

  const popup = page.getByRole('dialog');
  const editable = (fieldId: string) => popup.locator(`[data-field-id="${fieldId}"] [contenteditable=true]`);
  await expect(editable('sentence').first()).toBeVisible();
  await expect(editable('translations')).toHaveCount(0);
  await expect(popup.locator('[data-field-id="translations"] button:has(.i-mdi-lock-outline)')).toBeVisible();
  await editable('sentence').first().click();
  await page.keyboard.type('a sentence');
  await popup.getByRole('button', {name: 'Next'}).click();

  // The second meaning has no example yet, and a new one can fill everything
  await expect(popup.getByText('1 of 10 done').first()).toBeVisible();
  await expect(editable('translations').first()).toBeVisible();
  await popup.getByRole('button', {name: 'Close'}).last().click();
  await expect(popup).toBeHidden();

  await page.getByRole('button', {name: 'Done', exact: true}).click();
  await page.getByRole('button', {name: /Review/}).click();
  await page.locator('p:has-text("0000")').first().click();
  await expect(popup.locator('[data-field-id="gloss"] input').first()).toBeVisible();
  await expect(popup.locator('[data-field-id="gloss"] input:not([readonly])')).toHaveCount(0);
  await expect(popup.locator('[data-field-id="gloss"] button:has(.i-mdi-lock-outline)').first()).toBeVisible();
  await expect(popup.locator('[data-field-id="definition"] [contenteditable=true]').first()).toBeVisible();
});

test('a meaning stays when its examples are all that the view shows, and they are read-only', async ({page}) => {
  await openWord(page, () => true);
  await page.evaluate(base => window.__PLAYWRIGHT_UTILS__.addCustomView({
    id: crypto.randomUUID(), name: 'Only examples', base,
    entryFields: [{fieldId: 'lexemeForm'}], senseFields: [], exampleFields: [{fieldId: 'sentence', isReadOnly: true}],
  }), ViewBase.FwLite);
  await selectView(page, 'Only examples');
  await expect(page.locator('[data-field-id="sentence"]:visible')).toHaveCount(1);
  await expect(page.locator('[data-field-id="gloss"]:visible')).toHaveCount(0);
  await expect(page.getByRole('button', {name: /Add (meaning|example)/i})).toHaveCount(0);
  await expect(page.locator('button:has(.i-mdi-trash-can):visible')).toHaveCount(0);
});

test('saving a view says what the form opened with, so that marks from elsewhere stay', async ({page}) => {
  await new DemoProjectPage(page).goto();
  await page.evaluate(async ({base, role}) => {
    const {addCustomView, setProjectRole, demoApi} = window.__PLAYWRIGHT_UTILS__;
    setProjectRole(role);
    await addCustomView({
      id: crypto.randomUUID(), name: 'Mine', base,
      entryFields: [{fieldId: 'lexemeForm'}, {fieldId: 'note', isReadOnly: true}], senseFields: [{fieldId: 'gloss'}], exampleFields: [],
    });
    const update = demoApi.updateCustomView.bind(demoApi);
    demoApi.updateCustomView = (view, before) => {
      (window as {sent?: unknown}).sent = JSON.parse(JSON.stringify({view, before}));
      return update(view, before);
    };
  }, {base: ViewBase.FwLite, role: UserProjectRole.Manager});
  await page.locator('button:has(.i-mdi-layers)').first().click();
  await page.getByRole('button', {name: 'Manage views'}).click();
  await page.getByRole('button', {name: 'Edit Mine'}).click();
  const edit = page.getByRole('dialog', {name: 'Edit Custom View'});
  await choose(edit, 'Gloss', 'Read-only');
  await edit.getByRole('button', {name: 'Save View'}).click();
  await expect(edit).toBeHidden();
  const {view, before} = await page.evaluate(() => (window as unknown as {sent: Record<'view' | 'before', ICustomView>}).sent);
  expect(view.senseFields).toEqual([{fieldId: 'gloss', isReadOnly: true}]);
  expect(before?.senseFields).toEqual([{fieldId: 'gloss'}]);
  expect(before?.entryFields).toEqual([{fieldId: 'lexemeForm'}, {fieldId: 'note', isReadOnly: true}]);
});

for (const viewport of [{width: 1280, height: 900}, {width: 390, height: 844}]) {
  test(`a manager makes a field read-only (${viewport.width} px)`, async ({page}, testInfo) => {
    await page.setViewportSize(viewport);
    await new DemoProjectPage(page).goto();
    const id = await page.evaluate(async ({base, role}) => {
      const {addCustomView, setProjectRole} = window.__PLAYWRIGHT_UTILS__;
      setProjectRole(role);
      return (await addCustomView({
        id: crypto.randomUUID(), name: 'Mine', base,
        entryFields: [{fieldId: 'lexemeForm'}, {fieldId: 'complexFormTypes'}, {fieldId: 'note', isReadOnly: true}, {fieldId: 'fromTheFuture', isReadOnly: true}],
        senseFields: [{fieldId: 'gloss'}], exampleFields: [],
      })).id;
    }, {base: ViewBase.FwLite, role: UserProjectRole.Manager});
    await page.locator('button:has(.i-mdi-layers)').first().click();
    await page.getByRole('button', {name: 'Manage views'}).click();
    await page.getByRole('button', {name: 'Edit Mine'}).click();
    const edit = page.getByRole('dialog', {name: 'Edit Custom View'});
    await choose(edit, 'Gloss', 'Read-only');
    await choose(edit, 'Note', 'Can be edited');
    await expect(edit.getByRole('button', {name: /^Definition:/})).toHaveCount(0);
    await expect(edit.getByRole('button', {name: 'Gloss: read-only'})).toHaveText('Read-only');
    const [button, box] = await Promise.all([
      edit.getByRole('button', {name: 'Uses components as: can be edited'}).boundingBox(),
      edit.locator('.border', {hasText: 'Uses components as'}).first().boundingBox(),
    ]);
    expect(button!.x + button!.width, 'the longest name leaves room for the button').toBeLessThan(box!.x + box!.width);
    await testInfo.attach('form', {body: await page.screenshot(), contentType: 'image/png'});
    if (process.env.SHOT) await page.screenshot({path: `${process.env.SHOT}-${viewport.width}.png`});
    await edit.getByRole('button', {name: 'Save View'}).click();
    await expect(edit).toBeHidden();
    const saved = await page.evaluate(id => window.__PLAYWRIGHT_UTILS__.demoApi.getCustomView(id), id);
    const marks = [...saved!.entryFields, ...saved!.senseFields].filter(f => f.isReadOnly).map(f => f.fieldId);
    expect(marks).toEqual(['fromTheFuture', 'gloss']);
  });
}

test('a word that nobody has written yet can be written down although the view shows the word as read-only', async ({page}) => {
  const {entryId} = await openWord(page, id => id === 'lexemeForm');
  const recorded = await page.evaluate(async id => {
    const {demoApi} = window.__PLAYWRIGHT_UTILS__;
    const recorded = {...(await demoApi.getEntry(id))!, id: crypto.randomUUID(), lexemeForm: {'seh-Zxxx-x-audio': 'my-recording'}, citationForm: {}, senses: []};
    await demoApi.createEntry(recorded, {includeComplexFormsAndComponents: false, autoAddMainPublication: false});
    return recorded.id;
  }, entryId);
  const word = page.locator('[data-field-id="lexemeForm"]');
  const lock = word.locator('button:has(.i-mdi-lock-outline)');
  const text = word.locator('input').first();
  const saved = () => page.evaluate(async id => (await window.__PLAYWRIGHT_UTILS__.demoApi.getEntry(id))!.lexemeForm, recorded);
  const open = (id: string) => page.evaluate(id => {
    const url = new URL(location.href);
    url.searchParams.set('entryId', id);
    history.pushState({}, '', url);
    dispatchEvent(new PopStateEvent('popstate'));
  }, id);

  await open(recorded);
  await expect(text).toHaveValue('');
  await expect(text).toBeEditable();
  await expect(lock).toHaveCount(0);
  // The recording is there, so it stays protected
  await word.locator('button:has(.i-mdi-dots-vertical)').click();
  await expect(page.getByRole('menuitem', {name: /Save as/i})).toBeVisible();
  await expect(page.getByRole('menuitem', {name: /Remove|Replace/})).toHaveCount(0);
  await page.keyboard.press('Escape');

  await text.fill('goot');
  await page.keyboard.press('Tab');
  await expect.poll(saved).toEqual({'seh-Zxxx-x-audio': 'my-recording', seh: 'goot'});
  await text.fill('goat'); // a slip can be corrected until the word is left
  await page.keyboard.press('Tab');
  await expect.poll(saved).toEqual({'seh-Zxxx-x-audio': 'my-recording', seh: 'goat'});

  await open(entryId);
  await expect(text).toHaveValue('0000');
  await expect(text).not.toBeEditable();
  await open(recorded);
  await expect(text).toHaveValue('goat');
  await expect(text).not.toBeEditable();
  await expect(lock).toBeVisible();
});
