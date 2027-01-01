import {expect, test, type Locator, type Page} from '@playwright/test';
import {ViewBase} from '$lib/dotnet-types/generated-types/MiniLcm/Models/ViewBase';
import {UserProjectRole} from '$lib/dotnet-types/generated-types/LcmCrdt/UserProjectRole';
import type {ICustomFieldDefinition} from '$lib/dotnet-types/generated-types/MiniLcm/Models/ICustomFieldDefinition';
import type {IEntry} from '$lib/dotnet-types/generated-types/MiniLcm/Models/IEntry';
import type {IViewField} from '$lib/dotnet-types/generated-types/MiniLcm/Models/IViewField';
import {DemoProjectPage} from './demo-project.page';

// From demo-custom-fields.ts. "ambuk" is the only word with texts in them.
const ids = {
  region: '3b0c6c1e-7a1b-5f0e-9c55-2f6f1d0a9b01',
  praiseName: 'e4a9b0d2-1f4e-5b7a-8d66-0e9b7c5a4f02',
  remark: '9e1f2a3b-4c5d-5e6f-8a7b-6c5d4e3f2a03',
  plural: 'c7b8c9d0-2e3f-5a4b-9c8d-7e6f5a4b3c04',
  speaker: '1f2e3d4c-5b6a-5978-8c7d-6e5f4a3b2c05',
};
const ambukId = '5db6e79d-de66-4ec6-84c1-af3cd170f90d';

function field(page: Page | Locator, id: string): Locator {
  return page.locator(`[data-field-id="custom-${id}"]`);
}

async function openAmbuk(page: Page): Promise<DemoProjectPage> {
  const projectPage = new DemoProjectPage(page);
  await projectPage.goto();
  await projectPage.selectEntryByFilter('ambuk');
  await expect(field(page, ids.region)).toBeVisible();
  return projectPage;
}

async function selectView(page: Page, name: string) {
  await page.locator('button:has(.i-mdi-layers)').filter({visible: true}).first().click();
  await page.getByRole('radio', {name}).click();
  await page.keyboard.press('Escape');
}

async function clear(textbox: Locator) {
  await textbox.click();
  await textbox.press('ControlOrMeta+A');
  await textbox.press('Backspace');
  await expect(textbox).toHaveText('');
  await textbox.blur();
}

async function getAmbuk(page: Page): Promise<IEntry> {
  return (await page.evaluate((id) => window.__PLAYWRIGHT_UTILS__.demoApi.getEntry(id), ambukId))!;
}

/** Each text as plain text */
function plain(texts: Record<string, {spans: {text: string}[]}> | undefined): Record<string, string> | undefined {
  return texts && Object.fromEntries(Object.entries(texts).map(([ws, text]) => [ws, text.spans.map(s => s.text).join('')]));
}
async function savedRegion(page: Page) {
  return plain((await getAmbuk(page)).customFields?.texts[ids.region]);
}
async function savedRemark(page: Page) {
  return plain((await getAmbuk(page)).senses[0].customFields?.texts[ids.remark]);
}

/** As a sync would bring it */
async function changeInFieldWorks(page: Page, change: {deleted?: string, renamed?: [string, string], notSynced?: string}) {
  await page.evaluate(async ({deleted, renamed, notSynced}) => {
    const {demoApi, setCustomFields} = window.__PLAYWRIGHT_UTILS__;
    setCustomFields((await demoApi.getCustomFieldDefinitions())
      .filter(({id}) => id !== deleted)
      .map(f => ({...f, label: f.id === renamed?.[0] ? renamed[1] : f.label, valuesAreSynced: f.valuesAreSynced && f.id !== notSynced})));
  }, change);
}

async function addView(page: Page, name: string, fields: {entryFields?: IViewField[], senseFields?: IViewField[], analysis?: {wsId: string}[], vernacular?: {wsId: string}[]}) {
  await page.evaluate(async (view) => {
    await window.__PLAYWRIGHT_UTILS__.addCustomView({
      id: crypto.randomUUID(), entryFields: [{fieldId: 'lexemeForm'}], senseFields: [{fieldId: 'gloss'}], exampleFields: [], ...view,
    });
  }, {name, base: ViewBase.FwLite, ...fields});
}

const custom = (id: string): IViewField => ({fieldId: `custom-${id}`});

for (const viewport of [{width: 1280, height: 900}, {width: 390, height: 844}]) {
  test.describe(`${viewport.width} px wide`, () => {
    test.use({viewport});

    test('Lite shows only the fields with text, and Classic all of them', async ({page}) => {
      await openAmbuk(page);
      await expect(field(page, ids.region)).toContainText('Region');
      await expect(field(page, ids.region)).toContainText('Along the river');
      await expect(field(page, ids.speaker)).toContainText('An older farmer');
      await expect(field(page, ids.praiseName)).toHaveCount(0);
      await expect(field(page, ids.plural)).toHaveCount(0);

      await selectView(page, 'FieldWorks Classic');
      await expect(field(page, ids.praiseName)).toBeVisible();
      await expect(field(page, ids.plural)).toBeVisible();
      // Dates and lists can't be shown, and must not look empty
      await expect(page.getByText('Date collected')).toHaveCount(0);
      // After the built-in fields, each in a row of its own
      const boxes = await Promise.all([
        page.locator('[data-field-id="publishIn"]'), field(page, ids.praiseName), field(page, ids.region),
      ].map(f => f.boundingBox()));
      expect(boxes[1]!.y).toBeGreaterThanOrEqual(boxes[0]!.y + boxes[0]!.height);
      expect(boxes[2]!.y).toBeGreaterThanOrEqual(boxes[1]!.y + boxes[1]!.height);
    });

    test('texts are saved, and a cleared field stays until one leaves the word', async ({page}) => {
      const projectPage = await openAmbuk(page);
      const region = field(page, ids.region).getByRole('textbox').first();
      await clear(region); // fill() alone can add to the text on a phone, where focus moves the cursor to the end
      await region.fill('In the hills');
      await page.keyboard.press('Tab');
      await expect.poll(() => savedRegion(page)).toEqual({en: 'In the hills', pt: 'Ao longo do rio'});

      const note = field(page, ids.remark).getByRole('textbox');
      await clear(note);
      await expect.poll(async () => (await getAmbuk(page)).senses[0].customFields).toEqual({texts: {}});
      await expect(note).toBeVisible();
      await note.fill('new');
      await note.blur();
      await expect.poll(() => savedRemark(page)).toEqual({seh: 'new'});

      await clear(note);
      await expect.poll(async () => (await getAmbuk(page)).senses[0].customFields).toEqual({texts: {}});
      if (viewport.width < 768) return;
      await projectPage.selectEntryByFilter('balik');
      await projectPage.selectEntryByFilter('ambuk');
      await expect(field(page, ids.region)).toBeVisible();
      await expect(note).toHaveCount(0);
    });

    test('Lite offers the empty fields, so that the first text can be typed', async ({page}) => {
      await openAmbuk(page);
      const more = page.getByRole('button', {name: 'More fields'});
      await expect(more).toHaveCount(2); // the only field of the example has text
      await more.first().click();
      await page.getByRole(viewport.width < 768 ? 'button' : 'menuitem', {name: 'Praise name'}).click();
      const textbox = field(page, ids.praiseName).getByRole('textbox');
      await expect(textbox).toBeFocused();
      await expect(more).toHaveCount(1);
      await page.keyboard.type('praised');
      await textbox.blur();
      await expect.poll(async () => plain((await getAmbuk(page)).customFields?.texts[ids.praiseName])).toEqual({seh: 'praised'});
      await expect(textbox).toHaveText('praised');

      await selectView(page, 'FieldWorks Classic');
      await expect(field(page, ids.plural)).toBeVisible();
      await expect(more).toHaveCount(0);
    });
  });
}

test('a single text shows in its own language, also when the view hides that one', async ({page}) => {
  await openAmbuk(page);
  await addView(page, 'Other languages', {senseFields: [custom(ids.remark)], analysis: [{wsId: 'pt'}], vernacular: [{wsId: 'ny'}]});
  await selectView(page, 'Other languages');
  const note = field(page, ids.remark);
  await expect(note.getByRole('textbox')).toHaveCount(1);
  await expect(note).toContainText('ambuka');
  await expect(note.getByText('Sen', {exact: true})).toBeVisible();
});

test('a text in a language the project does not list can be read but not changed', async ({page}) => {
  await openAmbuk(page);
  await page.evaluate(async ({ambukId, note}) => {
    const {demoApi} = window.__PLAYWRIGHT_UTILS__;
    const before = (await demoApi.getEntry(ambukId))!;
    const after = structuredClone(before);
    after.senses[0].customFields!.texts[note] = {qaa: {spans: [{text: 'unlisted', ws: 'qaa'}]}};
    await demoApi.updateEntry(before, after);
  }, {ambukId, note: ids.remark});
  const note = field(page, ids.remark);
  await expect(note).toContainText('unlisted');
  await expect(note.getByRole('textbox')).toHaveCount(1);
  await expect(note.getByRole('textbox')).toHaveAttribute('contenteditable', 'false');
});

test('someone who can only read sees the texts', async ({page}) => {
  await openAmbuk(page);
  await page.evaluate(() => window.__PLAYWRIGHT_UTILS__.setWrite(false));
  for (const id of [ids.region, ids.remark, ids.speaker]) {
    await expect(field(page, id).getByRole('textbox').first()).toHaveAttribute('contenteditable', 'false');
  }
  await expect(page.getByRole('button', {name: 'More fields'})).toHaveCount(0);
});

test('a change in another language arrives while typing, and both stay', async ({page}) => {
  await openAmbuk(page);
  await field(page, ids.region).getByRole('textbox').first().click();
  await page.keyboard.press('End');
  await page.keyboard.type(' bank');
  await page.evaluate(async ({ambukId, region}) => {
    const {demoApi} = window.__PLAYWRIGHT_UTILS__;
    const before = (await demoApi.getEntry(ambukId))!;
    const after = structuredClone(before);
    after.customFields!.texts[region].pt = {spans: [{text: 'Nas colinas', ws: 'pt'}]};
    await demoApi.updateEntry(before, after);
  }, {ambukId, region: ids.region});
  await expect(field(page, ids.region)).toContainText('Nas colinas');
  await page.keyboard.type('!');
  await page.keyboard.press('Tab');
  await expect.poll(() => savedRegion(page)).toEqual({en: 'Along the river bank!', pt: 'Nas colinas'});
});

test('the same text changed elsewhere while typing is replaced, and shown to copy', async ({page}) => {
  await openAmbuk(page);
  const region = field(page, ids.region);
  await region.getByRole('textbox').first().click();
  await page.keyboard.press('End');
  await page.keyboard.type(' mine');
  await page.evaluate(async ({ambukId, region}) => {
    const {demoApi} = window.__PLAYWRIGHT_UTILS__;
    const before = (await demoApi.getEntry(ambukId))!;
    const after = structuredClone(before);
    after.customFields!.texts[region].en = {spans: [{text: 'theirs', ws: 'en'}]};
    await demoApi.updateEntry(before, after);
  }, {ambukId, region: ids.region});
  const note = region.getByRole('status').filter({hasText: 'Your text replaces "theirs"'});
  await expect(note).toBeVisible();
  await page.keyboard.type('!');
  await expect(region.getByRole('textbox').first()).toHaveText('Along the river mine!');
  await page.keyboard.press('Tab');
  await expect.poll(() => savedRegion(page)).toHaveProperty('en', 'Along the river mine!');
  await expect(note).toBeVisible();
});

test('a single text that arrives in another language while typing does not take the typed text away', async ({page}) => {
  await openAmbuk(page);
  await field(page, ids.remark).getByRole('textbox').click();
  await page.keyboard.press('End');
  await page.keyboard.type(' mine');
  await page.evaluate(async ({ambukId, note}) => {
    const {demoApi} = window.__PLAYWRIGHT_UTILS__;
    const before = (await demoApi.getEntry(ambukId))!;
    const after = structuredClone(before);
    after.senses[0].customFields!.texts[note] = {en: {spans: [{text: 'theirs', ws: 'en'}]}};
    await demoApi.updateEntry(before, after);
  }, {ambukId, note: ids.remark});
  await expect.poll(async () => (await getAmbuk(page)).senses[0].customFields?.texts[ids.remark]).toHaveProperty('en');
  await page.waitForTimeout(500); // the editor gets the new entry
  await page.keyboard.press('Tab');
  await expect.poll(() => savedRemark(page)).toEqual({seh: 'ambuka mine'});
  await expect(field(page, ids.remark)).toContainText('ambuka mine');
  await expect(field(page, ids.remark)).toContainText('Your text replaces "theirs"');
});

test('a single text that arrives in another language while one is being cleared stays', async ({page}) => {
  await openAmbuk(page);
  const note = field(page, ids.remark).getByRole('textbox');
  await note.click();
  await page.keyboard.press('ControlOrMeta+A');
  await page.keyboard.press('Backspace');
  await page.evaluate(async ({ambukId, note}) => {
    const {demoApi} = window.__PLAYWRIGHT_UTILS__;
    const before = (await demoApi.getEntry(ambukId))!;
    const after = structuredClone(before);
    after.senses[0].customFields!.texts[note] = {en: {spans: [{text: 'theirs', ws: 'en'}]}};
    await demoApi.updateEntry(before, after);
  }, {ambukId, note: ids.remark});
  await page.waitForTimeout(500); // the editor gets the new entry
  await page.keyboard.press('Tab');
  await expect(field(page, ids.remark)).toContainText('theirs');
  await expect.poll(() => savedRemark(page)).toEqual({en: 'theirs'});
});

test('a change that arrives after typing in the same text shows', async ({page}) => {
  await openAmbuk(page);
  const textbox = field(page, ids.region).getByRole('textbox').first();
  await textbox.fill('In the hills');
  await textbox.blur();
  await expect.poll(() => savedRegion(page)).toHaveProperty('en', 'In the hills');
  await page.evaluate(async ({ambukId, region}) => {
    const {demoApi} = window.__PLAYWRIGHT_UTILS__;
    const before = (await demoApi.getEntry(ambukId))!;
    const after = structuredClone(before);
    after.customFields!.texts[region].en = {spans: [{text: 'In the valley', ws: 'en'}]};
    await demoApi.updateEntry(before, after);
  }, {ambukId, region: ids.region});
  await expect(textbox).toHaveText('In the valley');
});

test('text is saved when another word is opened while typing', async ({page}) => {
  const projectPage = await openAmbuk(page);
  await field(page, ids.region).getByRole('textbox').first().click();
  await page.keyboard.press('End');
  await page.keyboard.type(' bank');
  await projectPage.selectEntryByFilter('balik');
  await expect.poll(() => savedRegion(page)).toEqual({en: 'Along the river bank', pt: 'Ao longo do rio'});
});

test('a field renamed in FieldWorks while typing keeps text and focus', async ({page}) => {
  await openAmbuk(page);
  const textbox = field(page, ids.region).getByRole('textbox').first();
  await textbox.click();
  await page.keyboard.press('End');
  await page.keyboard.type(' ba');
  await changeInFieldWorks(page, {renamed: [ids.region, 'Area']});
  await expect(field(page, ids.region)).toContainText('Area');
  await expect(textbox).toBeFocused();
  await page.keyboard.type('nk');
  await page.keyboard.press('Tab');
  await expect.poll(() => savedRegion(page)).toEqual({en: 'Along the river bank', pt: 'Ao longo do rio'});
});

test('a field deleted in FieldWorks while typing gives the text back, and the word can still be saved', async ({page}) => {
  await openAmbuk(page);
  await field(page, ids.region).getByRole('textbox').first().click();
  await page.keyboard.press('End');
  await page.keyboard.type(' bank');
  await changeInFieldWorks(page, {deleted: ids.region});
  await expect(field(page, ids.region)).toHaveCount(0);
  const notice = page.getByText('The field "Region" was deleted in FieldWorks Classic');
  await expect(notice).toBeVisible();
  await expect(page.getByText('Along the river bank')).toBeVisible();

  const gloss = page.locator('[data-field-id="gloss"]').getByRole('textbox').first();
  await gloss.fill('go across');
  await gloss.blur();
  await expect.poll(async () => (await getAmbuk(page)).senses[0].gloss.en).toBe('go across');
  expect((await getAmbuk(page)).customFields).toEqual({texts: {}});
});

test('a field shows once its definition and its texts are here', async ({page}) => {
  await openAmbuk(page);
  await changeInFieldWorks(page, {notSynced: ids.region});
  await expect(field(page, ids.region)).toHaveCount(0);
  await expect(page.getByText('was deleted in FieldWorks Classic')).toHaveCount(0);
  await page.evaluate(async (region) => {
    const {demoApi, setCustomFields} = window.__PLAYWRIGHT_UTILS__;
    setCustomFields((await demoApi.getCustomFieldDefinitions()).map((f: ICustomFieldDefinition) => f.id === region ? {...f, valuesAreSynced: true} : f));
  }, ids.region);
  await expect(field(page, ids.region)).toContainText('Along the river');
});

test('a custom view shows the ticked fields in its order, empty ones too', async ({page}) => {
  await openAmbuk(page);
  await addView(page, 'Fields', {entryFields: [{fieldId: 'lexemeForm'}, custom(ids.region), custom(ids.praiseName)], senseFields: []});
  await selectView(page, 'Fields');
  await expect(field(page, ids.praiseName)).toBeVisible();
  const [region, praiseName] = await Promise.all([ids.region, ids.praiseName].map(id => field(page, id).boundingBox()));
  expect(praiseName!.y).toBeGreaterThan(region!.y);
  await expect(field(page, ids.speaker)).toHaveCount(0);
});

test('a custom view without custom fields says so where views are chosen', async ({page}) => {
  await openAmbuk(page);
  await addView(page, 'Old', {});
  await selectView(page, 'Old');
  await expect(field(page, ids.region)).toHaveCount(0);
  await expect(page.getByRole('button', {name: 'More fields'})).toHaveCount(0);
  await page.locator('button:has(.i-mdi-layers)').filter({visible: true}).first().click();
  const note = page.getByText("This view doesn't show your project's custom fields.");
  await expect(note).toBeVisible();
  await page.getByRole('radio', {name: 'FieldWorks Lite'}).click();
  await expect(note).toHaveCount(0);
});

test('a view with only a custom field of the meaning still shows the meanings', async ({page}) => {
  await openAmbuk(page);
  await addView(page, 'Plurals', {senseFields: [custom(ids.plural)]});
  await selectView(page, 'Plurals');
  await expect(field(page, ids.plural)).toBeVisible();
});

test('a meaning can be added with only a custom field, where the view shows nothing else', async ({page}) => {
  await openAmbuk(page);
  await addView(page, 'Plurals', {senseFields: [custom(ids.plural)]});
  await selectView(page, 'Plurals');
  await page.getByRole('button', {name: 'Add meaning'}).click();
  const dialog = page.getByRole('dialog', {name: 'Add meaning'});
  await dialog.getByRole('button', {name: 'Add meaning'}).click();
  await expect(dialog.getByText('Fill in at least one field')).toBeVisible();
  await field(dialog, ids.plural).getByRole('textbox').first().fill('zambuk');
  await dialog.getByRole('button', {name: 'Add meaning'}).click();
  await expect(dialog).toHaveCount(0);
  await expect.poll(async () => plain((await getAmbuk(page)).senses[1]?.customFields?.texts[ids.plural])).toEqual({seh: 'zambuk'});
});

test('a word whose custom texts are not known shows no empty fields', async ({page}) => {
  await openAmbuk(page);
  await selectView(page, 'FieldWorks Classic');
  await expect(field(page, ids.praiseName)).toBeVisible();
  await page.evaluate(async (ambukId) => {
    const {demoApi} = window.__PLAYWRIGHT_UTILS__;
    const before = (await demoApi.getEntry(ambukId))!;
    await demoApi.updateEntry(before, {...before, customFields: undefined});
  }, ambukId);
  await expect(field(page, ids.praiseName)).toHaveCount(0);
  await expect(field(page, ids.remark)).toBeVisible();
});

test.describe('in the view form', () => {
  async function openForm(page: Page, view: string): Promise<Locator> {
    await page.evaluate((role) => window.__PLAYWRIGHT_UTILS__.setProjectRole(role), UserProjectRole.Manager);
    await page.getByRole('button').filter({has: page.locator('.i-mdi-layers')}).first().click();
    await page.getByRole('button', {name: 'Manage views'}).click();
    await page.getByRole('button', {name: `Edit ${view}`}).click();
    return page.getByRole('dialog', {name: 'Edit custom view'});
  }

  test('fields can be ticked and moved, and unknown ids stay', async ({page}) => {
    await openAmbuk(page);
    await addView(page, 'Fields', {entryFields: [{fieldId: 'lexemeForm'}, custom('deleted'), custom(ids.region)]});
    const form = await openForm(page, 'Fields');
    await expect(form.getByText('Only in FieldWorks Classic: Date collected')).toBeVisible();
    await expect(form.getByRole('button', {name: 'Move Region'})).toHaveCount(0); // the only one
    await form.getByRole('checkbox', {name: 'Praise name'}).click();
    await form.getByRole('button', {name: 'Move Region'}).focus();
    await page.keyboard.press('Enter');
    await page.getByRole('menuitem', {name: /2:/}).click();
    await expect(form.getByText('Region moved to position 2 of 2')).toBeAttached();
    await expect(form.getByRole('button', {name: 'Move Region'})).toBeFocused();
    await form.getByRole('button', {name: 'Save view'}).click();
    await expect(form).toHaveCount(0);

    const saved = await page.evaluate(async () => (await window.__PLAYWRIGHT_UTILS__.demoApi.getCustomViews()).find(v => v.name === 'Fields')!);
    expect(saved.entryFields).toEqual([{fieldId: 'lexemeForm'}, custom('deleted'), custom(ids.praiseName), custom(ids.region)]);
  });

  test('a field can be made read-only, and keeps that when it is moved', async ({page}) => {
    await openAmbuk(page);
    await addView(page, 'Fields', {entryFields: [{fieldId: 'lexemeForm'}, custom(ids.praiseName), {...custom(ids.region), isReadOnly: true}]});
    const form = await openForm(page, 'Fields');
    await form.getByRole('button', {name: 'Praise name: can be edited'}).click();
    await page.getByRole('option', {name: 'Read-only'}).click();
    await form.getByRole('checkbox', {name: 'Plural'}).click();
    await form.getByRole('button', {name: 'Move Region'}).focus();
    await page.keyboard.press('Enter');
    await page.getByRole('menuitem', {name: /1:/}).click();
    await form.getByRole('button', {name: 'Save View'}).click();
    await expect(form).toHaveCount(0);
    const saved = await page.evaluate(async () => (await window.__PLAYWRIGHT_UTILS__.demoApi.getCustomViews()).find(v => v.name === 'Fields')!);
    expect(saved.entryFields.filter(f => f.isReadOnly).map(f => f.fieldId)).toEqual([custom(ids.region).fieldId, custom(ids.praiseName).fieldId]);

    await page.keyboard.press('Escape');
    await selectView(page, 'Fields');
    const region = field(page, ids.region);
    await expect(region).toContainText('Along the river');
    await expect(region.getByRole('button', {name: 'Region: read-only in this view'})).toBeVisible();
    await expect(region.locator('[contenteditable=true]')).toHaveCount(0);
    await expect(page.locator('[data-field-id="lexemeForm"] input:not([readonly])').first()).toBeVisible();
  });

  test('another base for the view leaves the custom fields as they are', async ({page}) => {
    await openAmbuk(page);
    await page.evaluate((role) => window.__PLAYWRIGHT_UTILS__.setProjectRole(role), UserProjectRole.Manager);
    await page.getByRole('button').filter({has: page.locator('.i-mdi-layers')}).first().click();
    await page.getByRole('button', {name: 'Manage views'}).click();
    await page.getByRole('button', {name: /create|new/i}).filter({visible: true}).last().click();
    const form = page.getByRole('dialog', {name: 'New custom view'});
    await form.getByRole('checkbox', {name: 'Region'}).click();
    await form.getByRole('radio', {name: 'FieldWorks Classic'}).click();
    await expect(form.getByRole('checkbox', {name: 'Praise name'})).toBeChecked();
    await expect(form.getByRole('checkbox', {name: 'Region'})).not.toBeChecked();
  });

  test('a field without its texts yet keeps its tick', async ({page}) => {
    await openAmbuk(page);
    await addView(page, 'Fields', {entryFields: [{fieldId: 'lexemeForm'}, custom(ids.region)]});
    await changeInFieldWorks(page, {notSynced: ids.region});
    const form = await openForm(page, 'Fields');
    const checkbox = form.getByRole('checkbox', {name: 'Region'});
    await expect(checkbox).toBeDisabled();
    await expect(checkbox).toBeChecked();
  });
});

test('the new word dialog has the fields that a custom view ticks', async ({page}) => {
  await openAmbuk(page);
  await page.getByRole('button', {name: 'New word'}).first().click();
  const dialog = page.getByRole('dialog', {name: 'New word'});
  await expect(dialog).toBeVisible();
  await expect(field(dialog, ids.region)).toHaveCount(0);
  await page.keyboard.press('Escape');

  await addView(page, 'Fields', {entryFields: [{fieldId: 'lexemeForm'}, custom(ids.praiseName)], senseFields: [custom(ids.plural)]});
  await selectView(page, 'Fields');
  await page.getByRole('button', {name: 'New word'}).first().click();
  await dialog.locator('[data-field-id="lexemeForm"]').getByRole('textbox').first().fill('zzz');
  await field(dialog, ids.praiseName).getByRole('textbox').fill('praised');
  await field(dialog, ids.plural).getByRole('textbox').first().fill('zzzs');
  await dialog.getByRole('button', {name: 'Add word'}).click();
  await expect(dialog).toHaveCount(0);
  const entry = await page.evaluate(async () => (await window.__PLAYWRIGHT_UTILS__.demoApi.searchEntries('zzz'))[0]);
  expect(plain(entry.customFields?.texts[ids.praiseName])).toEqual({seh: 'praised'});
  expect(plain(entry.senses[0].customFields?.texts[ids.plural])).toEqual({seh: 'zzzs'});
});
