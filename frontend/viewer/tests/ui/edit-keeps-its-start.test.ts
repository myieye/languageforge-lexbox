import {expect, test, type Locator, type Page} from '@playwright/test';

import type {IEntry} from '$lib/dotnet-types';
import {MorphTypeKind} from '$lib/dotnet-types/generated-types/MiniLcm/Models/MorphTypeKind';
import {DemoProjectPage} from './demo-project.page';

type Saved = {before: IEntry; after: IEntry};
declare global {
  interface Window {
    saves: Saved[];
  }
}

let projectPage: DemoProjectPage;
let entryId: string;

test.beforeEach(async ({page}) => {
  projectPage = new DemoProjectPage(page);
  await projectPage.goto();
  entryId = await projectPage.api.getEntryIdAtIndex(1);
  await page.evaluate(async (entryId) => {
    const api = window.__PLAYWRIGHT_UTILS__.demoApi;
    const entry = (await api.getEntry(entryId))!;
    function rich(ws: string, text: string) {
      return {[ws]: {spans: [{text, ws}]}};
    }
    const senseId = crypto.randomUUID();
    await api.updateEntry(entry, {
      ...entry,
      lexemeForm: {seh: 'lexeme-seh', ny: 'lexeme-ny'},
      citationForm: {seh: 'citation-seh'},
      note: rich('en', 'note-en'),
      senses: [{
        id: senseId, entryId, gloss: {en: 'gloss-en', pt: 'gloss-pt'}, definition: rich('en', 'definition-en'),
        partOfSpeechId: undefined, semanticDomains: [], pictures: [], exampleSentences: [],
      }],
    });
  }, entryId);
  // Not by its place: with the new name it has another one
  await projectPage.selectEntryByFilter('citation-seh');
  await expect(field(page, 'citationForm')).toHaveValue('citation-seh');
});

/** What the backend is asked to save by the page from now on. */
async function recordSaves(page: Page) {
  await page.evaluate(() => {
    const api = window.__PLAYWRIGHT_UTILS__.demoApi;
    const updateEntry = api.updateEntry.bind(api);
    window.saves = [];
    api.updateEntry = (before, after) => {
      window.saves.push(JSON.parse(JSON.stringify({before, after})) as Saved);
      return updateEntry(before, after);
    };
  });
}

async function onlySave(page: Page): Promise<Saved> {
  await expect.poll(() => page.evaluate(() => window.saves.length)).toBe(1);
  return page.evaluate(() => window.saves[0]);
}

type Texts = {lexemeForm?: Record<string, string>; citation?: string; note?: string; gloss?: Record<string, string>; morphType?: MorphTypeKind; domain?: string; senseInFront?: boolean};

/** Waits until it is on screen: the citation form always changes too. */
async function changeElsewhere(page: Page, texts: Texts) {
  const citation = texts.citation ?? 'citation-theirs';
  await page.evaluate(async ({entryId, texts, citation}) => {
    const api = window.__PLAYWRIGHT_UTILS__.demoApi;
    const before = (await api.getEntry(entryId))!;
    const after = structuredClone(before);
    after.citationForm = {seh: citation};
    Object.assign(after.lexemeForm, texts.lexemeForm);
    Object.assign(after.senses[0].gloss, texts.gloss);
    if (texts.note) after.note = {en: {spans: [{text: texts.note, ws: 'en'}]}};
    if (texts.morphType) after.morphType = texts.morphType;
    const domains = await api.getSemanticDomains();
    if (texts.domain) after.senses[0].semanticDomains = [domains.find((d) => d.name['en'] === texts.domain)!];
    if (texts.senseInFront) after.senses.unshift({...structuredClone(after.senses[0]), id: crypto.randomUUID(), gloss: {en: 'new'}});
    // the original, so that it isn't recorded as a save of the page
    await (Object.getPrototypeOf(api) as typeof api).updateEntry.call(api, before, after);
  }, {entryId, texts, citation});
  await expect(field(page, 'citationForm')).toHaveValue(citation);
}

function field(page: Page, fieldId: string, nth = 0) {
  return page.locator(`[data-field-id="${fieldId}"]`).first().locator('input, [contenteditable="true"]').nth(nth);
}

async function saved(): Promise<IEntry> {
  return (await projectPage.api.getEntry(entryId)) as IEntry;
}

test('a swapped lexeme form: the edit says which form the person started from', async ({page}) => {
  await recordSaves(page);
  const input = field(page, 'lexemeForm');
  await input.fill('typed');
  await changeElsewhere(page, {lexemeForm: {seh: 'other-seh', ny: 'other-ny'}, morphType: MorphTypeKind.Suffix});
  await expect(input).toHaveValue('typed');
  await input.blur();

  const {before, after} = await onlySave(page);
  expect(before.lexemeForm).toEqual({seh: 'lexeme-seh', ny: 'other-ny'});
  expect(after.lexemeForm).toEqual({seh: 'typed', ny: 'other-ny'});
  expect([before.morphType, after.morphType]).toEqual([MorphTypeKind.Suffix, MorphTypeKind.Suffix]);
  expect([before.citationForm, after.citationForm]).toEqual([{seh: 'citation-theirs'}, {seh: 'citation-theirs'}]);
});

test('the start stays the same after several changes elsewhere, and is new after a save', async ({page}) => {
  await recordSaves(page);
  const input = field(page, 'lexemeForm');
  await input.fill('typed');
  await changeElsewhere(page, {lexemeForm: {seh: 'theirs-1'}, citation: 'citation-1'});
  await changeElsewhere(page, {citation: 'citation-2'});
  await input.fill('typed more');
  await changeElsewhere(page, {lexemeForm: {seh: 'theirs-2'}, citation: 'citation-3'});
  await input.blur();
  expect((await onlySave(page)).before.lexemeForm.seh).toBe('lexeme-seh');

  await input.fill('typed again');
  await input.blur();
  await expect.poll(() => page.evaluate(() => window.saves.map((s) => [s.before.lexemeForm.seh, s.after.lexemeForm.seh])))
    .toEqual([['lexeme-seh', 'typed more'], ['typed more', 'typed again']]);
});

test('each language and field has its own start', async ({page}) => {
  await recordSaves(page);
  await field(page, 'gloss', 0).fill('typed');
  await changeElsewhere(page, {gloss: {en: 'theirs-en', pt: 'theirs-pt'}, note: 'note-theirs'});
  await field(page, 'gloss', 0).blur();

  const {before, after} = await onlySave(page);
  expect(before.senses[0].gloss).toEqual({en: 'gloss-en', pt: 'theirs-pt'});
  expect(after.senses[0].gloss).toEqual({en: 'typed', pt: 'theirs-pt'});
  expect(before.note).toEqual(after.note);
  expect((await saved()).note.en?.spans[0].text).toBe('note-theirs');
});

test('rich text', async ({page}) => {
  await recordSaves(page);
  const editor = field(page, 'note');
  await editor.click();
  await page.keyboard.press('End');
  await page.keyboard.type('!');
  await changeElsewhere(page, {note: 'note-theirs'});
  await expect(editor).toHaveText('note-en!');
  await editor.blur();

  const {before, after} = await onlySave(page);
  expect(before.note.en?.spans[0].text).toBe('note-en');
  expect(after.note.en?.spans[0].text).toBe('note-en!');
});

for (const when of ['before', 'after'] as const) {
  test(`typing that is taken back ${when} a change elsewhere doesn't revert that`, async ({page}) => {
    await recordSaves(page);
    const input = field(page, 'lexemeForm');
    await input.fill('typed');
    if (when === 'before') await input.fill('lexeme-seh');
    await changeElsewhere(page, {lexemeForm: {seh: 'theirs'}});
    if (when === 'after') await input.fill('lexeme-seh');
    await expect(input).toHaveValue('lexeme-seh');
    await input.blur();

    await expect(input).toHaveValue('theirs');
    expect((await saved()).lexemeForm.seh).toBe('theirs');
    expect(await page.evaluate(() => window.saves)).toEqual([]);
  });
}

test('ticks in a list are compared with the list as it is now', async ({page}) => {
  await recordSaves(page);
  await page.locator('[data-field-id="semanticDomains"]').getByRole('combobox').click();
  await page.getByRole('option', {name: 'Fruit'}).click();
  await changeElsewhere(page, {domain: 'Animal'});
  await expect(page.getByRole('option', {name: 'Animal'})).toHaveAttribute('aria-checked', 'true');
  await page.keyboard.press('Escape');

  const {before, after} = await onlySave(page);
  function names(entry: IEntry) {
    return entry.senses[0].semanticDomains.map((d) => d.name['en']).sort();
  }
  expect([names(before), names(after)]).toEqual([['Animal'], ['Animal', 'Fruit']]);
});

test('a sense that is moved while typing in it', async ({page}) => {
  await recordSaves(page);
  await field(page, 'gloss', 0).fill('typed');
  await changeElsewhere(page, {gloss: {en: 'theirs'}, senseInFront: true});
  await expect(page.locator('[data-field-id="gloss"]')).toHaveCount(2);
  await page.keyboard.type('!');
  await field(page, 'citationForm').focus();

  await expect.poll(async () => (await saved()).senses.map((s) => s.gloss.en)).toEqual(['new', 'typed!']);
  const befores = await page.evaluate(() => window.saves.map((s) => s.before.senses.at(-1)?.gloss.en));
  expect(befores).toEqual(['gloss-en', 'typed'].slice(0, befores.length));
});

/** Types a text while two others are being saved, which are then refused. */
async function typeAfterRefusedSaves(page: Page, input: Locator) {
  await page.evaluate(() => {
    const api = window.__PLAYWRIGHT_UTILS__.demoApi;
    const updateEntry = api.updateEntry.bind(api);
    api.updateEntry = async () => {
      await new Promise<void>((resolve) => window.addEventListener('test-refuse', () => resolve()));
      api.updateEntry = updateEntry;
      throw new Error('Simulated refusal');
    };
  });
  for (const text of ['refused', 'refused too']) {
    await input.fill(text);
    await input.blur();
  }
  await input.fill('typed');
  await page.evaluate(() => window.dispatchEvent(new Event('test-refuse')));
  await expect(page.locator('[data-sonner-toast]')).toHaveCount(2);
  await recordSaves(page);
}

test('typing on after a refused save starts from what was there before it', async ({page}) => {
  const input = field(page, 'lexemeForm');
  await typeAfterRefusedSaves(page, input);
  await changeElsewhere(page, {lexemeForm: {seh: 'theirs'}});
  await input.blur();
  const {before, after} = await onlySave(page);
  expect([before.lexemeForm.seh, after.lexemeForm.seh]).toEqual(['lexeme-seh', 'typed']);
});

test('typing on after a refused save, and leaving the field before the entry is refreshed', async ({page}) => {
  const input = field(page, 'lexemeForm');
  await page.evaluate(() => {
    const api = window.__PLAYWRIGHT_UTILS__.demoApi;
    const getEntry = api.getEntry.bind(api);
    api.getEntry = async (id) => {
      await new Promise((resolve) => setTimeout(resolve, 2000));
      return getEntry(id);
    };
  });
  await typeAfterRefusedSaves(page, input);
  await input.blur();
  const {before, after} = await onlySave(page);
  expect([before.lexemeForm.seh, after.lexemeForm.seh]).toEqual(['lexeme-seh', 'typed']);
});

test("typing that is taken back after a refused save doesn't revert a change elsewhere", async ({page}) => {
  const input = field(page, 'lexemeForm');
  await typeAfterRefusedSaves(page, input);
  await changeElsewhere(page, {lexemeForm: {seh: 'theirs'}});
  await input.fill('lexeme-seh');
  await input.blur();
  await expect(input).toHaveValue('theirs');
  expect(await page.evaluate(() => window.saves)).toEqual([]);
});

test('typing goes on after a restore', async ({page}) => {
  const input = field(page, 'lexemeForm');
  await input.fill('typed');
  await projectPage.api.deleteEntry(entryId);
  await page.getByRole('button', {name: 'Restore'}).click();
  await expect(page.getByRole('button', {name: 'Restore'})).toBeHidden();
  await expect.poll(async () => (await saved()).lexemeForm.seh).toBe('typed');

  await recordSaves(page);
  await input.fill('typed more');
  await changeElsewhere(page, {lexemeForm: {seh: 'theirs'}});
  await input.blur();
  const {before, after} = await onlySave(page);
  expect([before.lexemeForm.seh, after.lexemeForm.seh]).toEqual(['typed', 'typed more']);
});
