import {expect, test, type Page} from '@playwright/test';
import type {IActivityChange, IChangeContext, IHistoryLineItem, IProjectActivity, ISense} from '$lib/dotnet-types';
import type {IHistoryServiceJsInvokable} from '$lib/dotnet-types/generated-types/FwLiteShared/Services/IHistoryServiceJsInvokable';
import {DemoProjectPage} from './demo-project.page';

/**
 * Opens a word with a meaning "gone gloss" that was deleted, and one that wasn't.
 * The history does what the backend does.
 */
async function openWordWithDeletedMeaning(page: Page, {write = true, synced = true, others = true} = {}): Promise<string> {
  const projectPage = new DemoProjectPage(page);
  await projectPage.goto();
  const {entryId, headword} = await projectPage.api.getEntryWithEnglishGloss();
  await page.evaluate(async ({id, write, synced, others}) => {
    const {demoApi, setHistoryService, setWrite} = window.__PLAYWRIGHT_UTILS__;
    const entry = async () => structuredClone((await demoApi.getEntry(id))!);
    if (!others) for (const {id: senseId} of (await entry()).senses) await demoApi.deleteSense(id, senseId);
    const sense = {id: crypto.randomUUID(), entryId: id, gloss: {en: 'gone gloss'}, definition: {}, exampleSentences: [], semanticDomains: [], pictures: []} as unknown as ISense;
    const deleted = {...sense, deletedAt: '2026-10-02T10:00:00Z'};
    let isDeleted = true;
    const metadata = {authorName: 'Somebody', extraMetadata: synced ? {['SyncDate']: '2026-10-02T10:00:01Z'} : {}};
    const change = {commitId: 'c', entityId: sense.id, index: 0, change: {$type: 'delete:Sense'}};
    const {supportedFeatures} = demoApi;
    demoApi.supportedFeatures = async () => ({...await supportedFeatures.call(demoApi), history: true});
    await setWrite(write);
    setHistoryService({
      getDeletedParts: () => Promise.resolve({senses: isDeleted ? [deleted] : [], exampleSentences: []}),
      getHistory: (objectId: string) => Promise.resolve([{
        commitId: 'c', entityId: objectId, changeIndex: 0, changeName: objectId === sense.id ? 'Delete sense' : 'Edit entry', timestamp: '2026-10-02T10:00:00Z', metadata, change, info: {},
      } as unknown as IHistoryLineItem]),
      loadChangeContext: async () => ({
        commitId: 'c', changeIndex: 0, changeName: 'Delete sense', entityType: 'Sense', affectedEntries: [await entry()],
        previousSnapshot: sense, snapshot: deleted, currentSnapshot: isDeleted ? deleted : sense,
      } as unknown as IChangeContext),
      getVersionRestores: () => Promise.resolve({}),
      projectActivity: (skip: number) => Promise.resolve(skip ? [] : [{
        commitId: 'c', changeName: 'Delete sense', timestamp: '2026-10-02T10:00:00Z', metadata,
        changes: [{entity: change, info: {target: {text: 'gone gloss', homographNumber: 0}}} as unknown as IActivityChange],
      } as unknown as IProjectActivity]),
      listActivityAuthors: () => Promise.resolve([]),
      listActivityChangeTypes: () => Promise.resolve([]),
      restorePart: async (partId: string) => {
        if (partId !== sense.id || !isDeleted) throw new Error('Not deleted');
        isDeleted = false;
        await demoApi.createSense(id, structuredClone(sense));
        return {entry: await entry(), leftOut: []};
      },
    } as unknown as IHistoryServiceJsInvokable);
  }, {id: entryId, write, synced, others});
  await projectPage.selectEntryByFilter(headword);
  return entryId;
}

const glosses = (page: Page, id: string) => page.evaluate(async (id) => (await window.__PLAYWRIGHT_UTILS__.demoApi.getEntry(id))!.senses.map(s => s.gloss.en), id);

async function openHistory(page: Page) {
  await page.locator('[aria-haspopup="menu"]:has(.i-mdi-dots-vertical)').first().click();
  await page.getByRole('menuitem', {name: 'History'}).click();
  await expect(page.getByRole('heading', {name: 'History'})).toBeVisible();
}

test('the history of a word says that a meaning was deleted, and leads to where it can be restored', async ({page}) => {
  const id = await openWordWithDeletedMeaning(page);
  await openHistory(page);
  const dialog = page.getByRole('dialog');
  await dialog.getByRole('button', {name: 'See history of meanings and examples (1 deleted)'}).click();
  await expect(dialog.getByRole('heading', {name: 'Deleted'})).toBeVisible();
  await dialog.getByRole('row').filter({hasText: 'gone gloss'}).click();
  await expect(dialog.getByText('information that only exists there may be gone')).toBeVisible();
  expect(await glosses(page, id)).not.toContain('gone gloss');

  await dialog.getByRole('button', {name: 'Restore: gone gloss'}).click();

  await expect(dialog).toBeHidden();
  await expect(page.getByText('gone gloss\u2069 was restored')).toBeVisible();
  expect(await glosses(page, id)).toContain('gone gloss');
  await expect.poll(() => page.locator('[data-field-id="gloss"] input').evaluateAll(inputs => inputs.map(i => (i as HTMLInputElement).value))).toContain('gone gloss');
  await openHistory(page);
  await expect(dialog.getByRole('button', {name: 'See history of meanings and examples'})).not.toContainText('deleted');
});

test('the only meaning of a word can be restored too', async ({page}) => {
  const id = await openWordWithDeletedMeaning(page, {others: false, synced: false});
  await openHistory(page);
  const dialog = page.getByRole('dialog');
  await dialog.getByRole('button', {name: 'See history of meanings and examples (1 deleted)'}).click();
  await expect(dialog.getByText('Meaning gone gloss')).toBeVisible();
  await expect(dialog.getByText('may be gone')).toBeHidden();
  await dialog.getByRole('button', {name: 'Restore: gone gloss'}).click();
  await expect.poll(() => glosses(page, id)).toEqual(['gone gloss']);
});

test('a deleted meaning can be restored from Activity, which then opens its word', async ({page}) => {
  const id = await openWordWithDeletedMeaning(page);
  await page.getByRole('link', {name: 'Activity'}).or(page.getByRole('button', {name: 'Activity'})).first().click();
  await page.getByRole('button', {name: 'Restore: gone gloss'}).click();

  await expect(page).toHaveURL(new RegExp(`browse.*${id}`));
  expect(await glosses(page, id)).toContain('gone gloss');
});

test('people who may not edit see that a meaning was deleted, but no button', async ({page}) => {
  await openWordWithDeletedMeaning(page, {write: false});
  await openHistory(page);
  const dialog = page.getByRole('dialog');
  await dialog.getByRole('button', {name: 'See history of meanings and examples (1 deleted)'}).click();
  await dialog.getByRole('row').filter({hasText: 'gone gloss'}).click();
  await expect(dialog.getByText(/Delete (sense|meaning)|Deleted meaning/).first()).toBeVisible();
  await expect(dialog.getByRole('button', {name: /Restore/})).toHaveCount(0);
});

async function deleteFirstMeaning(page: Page) {
  await page.locator('h2').filter({hasText: 'Meaning'}).first().locator('xpath=..').locator('button:has(.i-mdi-trash-can)').click();
  await page.getByRole('alertdialog').getByRole('button', {name: /^Delete/}).click();
}
const message = (page: Page) => page.getByRole('listitem').filter({hasText: 'Meaning deleted'});

test('right after deleting a meaning, a message offers to restore it', async ({page}) => {
  const id = await openWordWithDeletedMeaning(page);
  await page.evaluate(async (id) => {
    const {demoApi, setHistoryService} = window.__PLAYWRIGHT_UTILS__;
    const {senses} = structuredClone((await demoApi.getEntry(id))!);
    setHistoryService({
      restorePart: async (partId: string) => {
        await demoApi.createSense(id, senses.find(s => s.id === partId)!);
        return {entry: await demoApi.getEntry(id), leftOut: []};
      },
    } as unknown as IHistoryServiceJsInvokable);
  }, id);
  const before = await glosses(page, id);
  await deleteFirstMeaning(page);
  await expect(message(page)).toContainText('You can also restore it later in Activity.');
  expect(await glosses(page, id)).toEqual(before.slice(1));

  await message(page).getByRole('button', {name: 'Restore'}).click();

  await expect.poll(async () => (await glosses(page, id)).toSorted()).toEqual(before.toSorted());
  await expect(message(page)).toBeHidden();
  await expect(page.getByText('was restored')).toBeVisible();
});

test('the message goes when the meaning comes back otherwise', async ({page}) => {
  const id = await openWordWithDeletedMeaning(page);
  const sense = await page.evaluate(async (id) => structuredClone((await window.__PLAYWRIGHT_UTILS__.demoApi.getEntry(id))!).senses[0], id);
  await deleteFirstMeaning(page);
  await expect(message(page)).toBeVisible();

  await page.evaluate(([id, sense]) => window.__PLAYWRIGHT_UTILS__.demoApi.createSense(id, sense), [id, sense] as const);

  await expect(message(page)).toBeHidden();
});

for (const width of [1280, 390]) {
  test(`what somebody else wrote in the meaning right before is named, beside the button that restores it (${width} pixels)`, async ({page}) => {
    await page.setViewportSize({width, height: 720});
    const id = await openWordWithDeletedMeaning(page);
    await page.evaluate((id) => {
      const {demoApi} = window.__PLAYWRIGHT_UTILS__;
      const updateEntry = demoApi.updateEntry.bind(demoApi);
      // Their save is stored right before the deletion
      demoApi.updateEntry = async (before, after) => {
        demoApi.updateEntry = updateEntry;
        const current = (await demoApi.getEntry(id))!;
        const theirs = structuredClone(current);
        theirs.senses[0].gloss.en = 'theirs';
        await updateEntry(current, theirs);
        return updateEntry(before, after);
      };
    }, id);
    await deleteFirstMeaning(page);

    const replaced = page.getByRole('listitem').filter({hasText: 'replaced something that was changed somewhere else'});
    await expect(replaced).toContainText('theirs');
    await expect(message(page)).toBeVisible();
    // Neither message covers the other's button
    await message(page).getByRole('button', {name: 'Restore'}).click({trial: true});
    await replaced.getByRole('button').first().click({trial: true});
  });
}

test('Activity names the meaning that came back, and says to which one an example came back', async ({page}) => {
  await openWordWithDeletedMeaning(page);
  await page.evaluate(() => {
    const info = {entry: {headword: 'word', homographNumber: 0}, sense: {label: 'gloss', number: '2'}};
    const activity = ['Sense', 'ExampleSentence'].map(type => ({
      commitId: type, changeName: '', timestamp: '2026-10-02T10:00:00Z', metadata: {extraMetadata: {['RestoredEntry']: type}},
      changes: [{entity: {commitId: type, entityId: type, index: 0, change: {$type: `jsonPatch:${type}`}}, info}],
    }));
    window.__PLAYWRIGHT_UTILS__.setHistoryService({
      projectActivity: (skip: number) => Promise.resolve(skip ? [] : activity),
      loadChangeContext: () => new Promise(() => {}),
      listActivityAuthors: () => Promise.resolve([]),
      listActivityChangeTypes: () => Promise.resolve([]),
    } as unknown as IHistoryServiceJsInvokable);
  });
  await page.getByRole('link', {name: 'Activity'}).or(page.getByRole('button', {name: 'Activity'})).first().click();

  const row = (text: RegExp) => page.getByRole('row').filter({hasText: text});
  await expect(row(/Restored meaning\s*word\s*›\s*2 · gloss/)).toBeVisible();
  await expect(row(/word\s*›\s*2 · gloss\s*Restored example/)).toBeVisible();
});

test('the history of a meaning says that it was restored, without calling it like its word', async ({page}) => {
  await openWordWithDeletedMeaning(page);
  await page.evaluate(() => {
    const change = {$type: 'jsonPatch:Sense', patchDocument: [{op: 'replace', path: '/DeletedAt', value: null}]};
    window.__PLAYWRIGHT_UTILS__.setHistoryService({
      getDeletedParts: () => Promise.resolve({senses: [], exampleSentences: []}),
      getHistory: (objectId: string) => Promise.resolve([{
        commitId: 'r', entityId: objectId, changeIndex: 0, changeName: '', timestamp: '2026-10-02T10:00:00Z', metadata: {extraMetadata: {}},
        change: {commitId: 'r', entityId: objectId, index: 0, change}, info: {entry: {headword: 'word', homographNumber: 0}, sense: {label: 'gloss', number: '1'}},
      }]),
      loadChangeContext: () => new Promise(() => {}),
      getVersionRestores: () => Promise.resolve({}),
    } as unknown as IHistoryServiceJsInvokable);
  });
  await openHistory(page);
  const dialog = page.getByRole('dialog');
  await dialog.getByRole('button', {name: 'See history of meanings and examples'}).click();
  await dialog.getByRole('row').first().click();

  const restored = dialog.getByRole('row').filter({hasText: 'Restored meaning'});
  await expect(restored).toBeVisible();
  await expect(restored).not.toContainText('word');
});
