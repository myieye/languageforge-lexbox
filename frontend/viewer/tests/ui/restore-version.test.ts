import {expect, test, type Page} from '@playwright/test';
import type {IChangeContext, IEntry, IHistoryLineItem} from '$lib/dotnet-types';
import type {IHistoryServiceJsInvokable} from '$lib/dotnet-types/generated-types/FwLiteShared/Services/IHistoryServiceJsInvokable';
import {demoCustomFieldIds} from '../../src/project/demo/demo-custom-fields';
import {DemoProjectPage} from './demo-project.page';

const oldNote = 'a long note that got lost';
const oldRegion = 'in the hills, before';

/**
 * Opens a word that has two versions: it was created with a note, then the note was emptied.
 * With `region`, the same happened to the text of a custom field.
 * The history does what the backend does, for the texts of a word.
 */
async function openWordWithHistory(page: Page, {write = true, newestIsSlow = false, wordIsSlow = false, region = false, note = oldNote} = {}): Promise<string> {
  const projectPage = new DemoProjectPage(page);
  await projectPage.goto();
  const {entryId, headword} = await projectPage.api.getEntryWithEnglishGloss();
  await page.evaluate(async ({id, note, region, write, newestIsSlow, wordIsSlow}) => {
    const {demoApi, setHistoryService, setWrite} = window.__PLAYWRIGHT_UTILS__;
    const now = async () => structuredClone(await demoApi.getEntry(id)) as unknown as IEntry;
    const start = await now();
    const rich = (text: string) => ({en: {spans: [{text, ws: 'en'}]}}) as unknown as IEntry['note'];
    const versions: IEntry[] = [
      {...start, note: rich(note), ...region && {customFields: {texts: {[region.id]: rich(region.text)}}}},
      {...start, note: {}, customFields: {texts: {}}},
    ];
    await demoApi.updateEntry(start, versions[1]);
    // The rich text editor and the demo add empty values that mean nothing
    const texts = ({citationForm, note, customFields}: IEntry) => ({citationForm, note, customFields});
    const same = (a: IEntry, b: IEntry) => JSON.stringify(texts(a)) === JSON.stringify(texts(b));

    const getVersionRestores: IHistoryServiceJsInvokable['getVersionRestores'] = async (commitId) => {
      const current = await now();
      const index = Number(commitId);
      const plan = (undo: boolean, fields: Partial<IEntry>) => {
        const restored = {...current, ...fields};
        return same(restored, current) ? undefined : {current, restored, currentSnapshotId: JSON.stringify(texts(current)), undo, leftOut: []};
      };
      if (newestIsSlow && index === 1) {
        await new Promise((resolve) => setTimeout(resolve, 1500));
        setTimeout(() => (window as unknown as {slowAnswered?: boolean}).slowAnswered = true, 100);
      }
      return {undo: index > 0 ? plan(true, {note: versions[index - 1].note, customFields: versions[index - 1].customFields}) : undefined, restore: plan(false, texts(versions[index]))};
    };
    const {supportedFeatures} = demoApi;
    demoApi.supportedFeatures = async () => ({...await supportedFeatures.call(demoApi), history: true});
    await setWrite(write);
    setHistoryService({
      getHistory: async (objectId: string) => {
        (window as {historyOf?: string}).historyOf = objectId;
        if (wordIsSlow && objectId === id) {
          await new Promise<void>((resolve) => (window as unknown as {answerNow: () => void}).answerNow = resolve);
          setTimeout(() => (window as unknown as {slowAnswered?: boolean}).slowAnswered = true, 100);
        }
        return versions.map((_, i) => ({
          commitId: `${i}`, entityId: objectId, changeIndex: 0, changeName: `Version ${i + 1}`, timestamp: `2026-10-0${i + 1}T10:00:00Z`,
          metadata: {extraMetadata: {}}, change: {commitId: `${i}`, entityId: id, index: 0, change: {}}, info: {},
        } as unknown as IHistoryLineItem));
      },
      loadChangeContext: (commitId: string) => Promise.resolve({
        commitId, changeIndex: 0, changeName: 'Edit entry', entityType: 'Entry', affectedEntries: [versions[1]],
        previousSnapshot: versions[Number(commitId) - 1], snapshot: versions[Number(commitId)], currentSnapshot: versions[1],
      } as unknown as IChangeContext),
      getVersionRestores,
      restoreVersion: async (commitId: string, objectId: string, undo: boolean, currentSnapshotId: string) => {
        const plans = await getVersionRestores(commitId, objectId);
        const plan = undo ? plans.undo : plans.restore;
        if (plan?.currentSnapshotId !== currentSnapshotId) return false;
        await demoApi.updateEntry(plan.current as IEntry, plan.restored as IEntry);
        return true;
      },
    } as unknown as IHistoryServiceJsInvokable);
  }, {id: entryId, note, region: region && {id: demoCustomFieldIds.region, text: oldRegion}, write, newestIsSlow, wordIsSlow});
  await projectPage.selectEntryByFilter(headword);
  return entryId;
}

async function openHistory(page: Page) {
  // a menu, or a drawer on a phone
  await page.locator('[aria-haspopup]:has(.i-mdi-dots-vertical)').filter({visible: true}).first().click();
  await page.locator('[role="menu"], [role="dialog"]').getByText('History', {exact: true}).click();
  await expect(page.getByRole('heading', {name: 'History'})).toBeVisible();
}

const citationForm = (page: Page) => page.locator('[data-field-id="citationForm"] input').first();

async function type(page: Page, text: string) {
  await citationForm(page).click();
  await page.keyboard.press('End');
  await page.keyboard.type(text);
}

const savedNote = (page: Page, id: string) => page.evaluate(async (id) => JSON.stringify((await window.__PLAYWRIGHT_UTILS__.demoApi.getEntry(id))!.note), id);

test('undoing the change that emptied a text brings it back, and keeps what was typed since', async ({page}) => {
  const id = await openWordWithHistory(page);
  await type(page, 'typed-since');
  await openHistory(page);

  await page.getByRole('button', {name: 'Undo this change'}).click();
  const review = page.getByRole('dialog');
  await expect(review.getByRole('heading', {name: 'Undo this change?'})).toBeFocused();
  await expect(review.getByText(oldNote)).toBeVisible();
  expect(await savedNote(page, id)).not.toContain(oldNote);
  await review.getByRole('button', {name: 'Undo this change'}).click();

  await expect(page.getByRole('dialog')).toBeHidden();
  await expect(page.getByText('Change undone')).toBeVisible();
  expect(await savedNote(page, id)).toContain(oldNote);
  await expect(citationForm(page)).toHaveValue(/typed-since/);
});

test('going back to an older version says once and truly what goes back', async ({page}) => {
  await openWordWithHistory(page);
  await openHistory(page);
  await page.getByRole('dialog').getByRole('row').last().click();
  await page.getByRole('button', {name: 'Restore this version'}).click();
  const review = page.getByRole('dialog');
  await expect(review.getByText(/^The word's own fields go back .* meanings, example sentences and links to other words stay as they are now\.$/)).toBeVisible();
  await expect(review.getByText(/All fields|stay as they are/)).toHaveCount(1);
});

test('an English text that starts with an Arabic word stays left-to-right in the history', async ({page}) => {
  await openWordWithHistory(page, {note: 'كتاب is a book.'});
  await openHistory(page);
  const dialog = page.getByRole('dialog');
  for (const [row, change] of [[0, 'Removed'], [1, 'Added']] as const) {
    await dialog.getByRole('row').nth(row).click();
    const text = dialog.locator('[data-ws="en"] [dir]').filter({hasText: `${change}: كتاب is a book.`});
    await expect(text).toBeVisible();
    await expect(text).toHaveCSS('direction', 'ltr');
  }
});

test("the history says what a word was created as in the project's first writing system", async ({page}) => {
  const id = await openWordWithHistory(page);
  await page.evaluate((id) => {
    const change = {$type: 'CreateEntryChange', ['LexemeForm']: {ny: 'second', seh: 'first'}};
    window.__PLAYWRIGHT_UTILS__.setHistoryService({
      getHistory: () => Promise.resolve([{commitId: '0', entityId: id, changeIndex: 0, changeName: 'Create entry', timestamp: '2026-10-01T10:00:00Z',
        metadata: {extraMetadata: {}}, change: {commitId: '0', entityId: id, index: 0, change}, info: {}}]),
      getDeletedParts: () => Promise.resolve({senses: [], exampleSentences: []}),
      loadChangeContext: () => new Promise(() => undefined),
      getVersionRestores: () => Promise.resolve({}),
    } as unknown as IHistoryServiceJsInvokable);
  }, id);
  await openHistory(page);
  await expect(page.getByRole('dialog').getByRole('row')).toContainText(/Created word\s*first/);
});

test('the history says which text the app kept by itself after a merge', async ({page}) => {
  const id = await openWordWithHistory(page);
  await page.evaluate((id) => {
    const change = {$type: 'jsonPatch:Entry', patchDocument: []};
    window.__PLAYWRIGHT_UTILS__.setHistoryService({
      getHistory: () => Promise.resolve([{commitId: '0', entityId: id, changeIndex: 0, changeName: 'Edit entry', timestamp: '2026-10-01T10:00:00Z',
        metadata: {authorName: 'Ben', extraMetadata: {['TakenAlong']: 'true'}}, change: {commitId: '0', entityId: id, index: 0, change},
        info: {keptFrom: {id: 'goes', headword: 'numba', homographNumber: 0}}}]),
      getDeletedParts: () => Promise.resolve({senses: [], exampleSentences: []}),
      loadChangeContext: () => new Promise(() => undefined),
      getVersionRestores: () => Promise.resolve({}),
    } as unknown as IHistoryServiceJsInvokable);
  }, id);
  await openHistory(page);
  const note = 'Text kept automatically after merging “numba”';
  await expect(page.getByRole('dialog').getByRole('row')).toContainText(note);
  await expect(page.getByRole('dialog').getByTestId('kept-after-merge')).toHaveText([note, note]);
});

test('the history of a word leads to the histories of its meanings and examples', async ({page}) => {
  const id = await openWordWithHistory(page);
  const senses = await page.evaluate(async id => {
    const {demoApi} = window.__PLAYWRIGHT_UTILS__;
    const {senses} = (await demoApi.getEntry(id))!;
    const second = {...structuredClone(senses[0]), id: crypto.randomUUID(), gloss: {en: 'second gloss'}, definition: {}, exampleSentences: [], pictures: []};
    await demoApi.createSense(id, second);
    await demoApi.createSense(id, {...structuredClone(second), id: crypto.randomUUID(), gloss: {}});
    return (await demoApi.getEntry(id))!.senses.map(({id, exampleSentences}) => ({id, examples: exampleSentences.length}));
  }, id);
  await openHistory(page);
  const dialog = page.getByRole('dialog');
  const link = dialog.getByRole('button', {name: 'See history of meanings and examples'});
  await link.click();
  await expect(dialog.getByRole('heading', {name: 'History of meanings and examples'})).toBeFocused();
  const rows = dialog.getByRole('row');
  await expect(rows).toHaveCount(senses.length + senses.reduce((sum, {examples}) => sum + examples, 0));
  await expect(rows.filter({hasText: 'Meaning 3'})).toHaveText('Meaning 3 No gloss');
  await rows.filter({hasText: 'second gloss'}).click();

  // Only its own changes: issue 1369 is unsure about mixing them
  await expect(dialog.getByRole('heading', {name: 'History', exact: true})).toBeVisible();
  await expect(dialog.getByText('Meaning 2 second gloss')).toBeVisible();
  await expect(rows).toHaveCount(2);
  const historyOf = () => page.evaluate(() => (window as {historyOf?: string}).historyOf);
  expect(await historyOf()).toBe(senses[1].id);

  await page.keyboard.press('Escape');
  await expect(rows.filter({hasText: 'second gloss'})).toBeVisible();
  await dialog.getByRole('button', {name: 'Back'}).click();
  await expect(link).toBeFocused();
  await expect.poll(historyOf).toBe(id);
  await page.keyboard.press('Escape');
  await expect(dialog).toBeHidden();
});

test('the slow history of a word does not take the place of that of its meaning', async ({page}) => {
  await openWordWithHistory(page, {wordIsSlow: true});
  await openHistory(page);
  const dialog = page.getByRole('dialog');
  await dialog.getByRole('button', {name: 'See history of meanings and examples'}).click();
  const parts = dialog.getByRole('heading', {name: 'History of meanings and examples'});
  if (await parts.isVisible()) await dialog.getByRole('row').filter({hasText: 'Meaning 1'}).click();
  // Only changes of what is shown can be undone here
  const undo = dialog.getByRole('button', {name: 'Undo this change'});
  await expect(undo).toBeVisible();
  expect(await page.evaluate(() => (window as unknown as {slowAnswered?: boolean}).slowAnswered)).toBeUndefined();

  await page.evaluate(() => (window as unknown as {answerNow: () => void}).answerNow());
  await page.waitForFunction(() => (window as unknown as {slowAnswered?: boolean}).slowAnswered);
  await expect(undo).toBeVisible();
});

test('an older version can be chosen, and cancelled step by step', async ({page}) => {
  const id = await openWordWithHistory(page);
  await openHistory(page);
  await page.getByRole('dialog').getByRole('row').last().click();
  const restore = page.getByRole('button', {name: 'Restore this version'});
  await restore.click();
  await expect(page.getByRole('heading', {name: 'Restore this version?'})).toBeVisible();

  await page.keyboard.press('Escape');
  await expect(restore).toBeFocused();
  await page.keyboard.press('Escape');
  await expect(page.getByRole('dialog')).toBeHidden();
  expect(await savedNote(page, id)).not.toContain(oldNote);
});

for (const [way, open] of [
  ['undoing the change', async (page: Page) => page.getByRole('button', {name: 'Undo this change'}).click()],
  ['restoring the version', async (page: Page) => {
    await page.getByRole('dialog').getByRole('row').last().click();
    await page.getByRole('button', {name: 'Restore this version'}).click();
  }],
] as const) {
  for (const viewport of [{width: 1280, height: 720}, {width: 390, height: 844}]) test(`${way} brings the text of a custom field back too at ${viewport.width}px`, async ({page}) => {
    await page.setViewportSize(viewport);
    const id = await openWordWithHistory(page, {region: true});
    await openHistory(page);
    await open(page);

    const review = page.getByRole('dialog');
    await expect(review.getByText('Region', {exact: true})).toBeVisible();
    await expect(review.getByText(oldRegion)).toBeVisible();
    await expect(review.getByText(oldNote)).toBeVisible();
    await review.getByRole('button', {name: /^(Undo this change|Restore)$/}).click();

    await expect(page.getByRole('dialog')).toHaveCount(0);
    await expect(page.locator(`[data-field-id="custom-${demoCustomFieldIds.region}"]`)).toContainText(oldRegion);
    const saved = await page.evaluate(async (id) => JSON.stringify((await window.__PLAYWRIGHT_UTILS__.demoApi.getEntry(id))!.customFields), id);
    expect(saved).toContain(oldRegion);
  });
}

test('what was typed just before is part of what is shown', async ({page}) => {
  await openWordWithHistory(page);
  await type(page, 'typed-now');
  await openHistory(page);
  await page.getByRole('dialog').getByRole('row').last().click();
  await page.getByRole('button', {name: 'Restore this version'}).click();

  await expect(page.getByRole('dialog').getByText('typed-now').first()).toBeVisible();
});

test('what changes after it was shown is shown before it is overwritten', async ({page}) => {
  const id = await openWordWithHistory(page);
  await openHistory(page);
  await page.getByRole('button', {name: 'Undo this change'}).click();
  const review = page.getByRole('dialog');
  await expect(review.getByText(oldNote)).toBeVisible();

  await page.evaluate(async (id) => {
    const {demoApi} = window.__PLAYWRIGHT_UTILS__;
    const before = structuredClone(await demoApi.getEntry(id)) as unknown as IEntry;
    await demoApi.updateEntry(before, {...before, citationForm: {...before.citationForm, seh: 'somebody-elses'}});
  }, id);
  await review.getByRole('button', {name: 'Undo this change'}).click();

  await expect(review.getByText(/was changed in the meantime/)).toBeVisible();
  await expect(review.getByText('somebody-elses').first()).toBeVisible();
  expect(await savedNote(page, id)).not.toContain(oldNote);
  await review.getByRole('button', {name: 'Undo this change'}).click();
  await expect(page.getByRole('dialog')).toBeHidden();
  expect(await savedNote(page, id)).toContain(oldNote);
});

test('people who may not edit get no restore button', async ({page}) => {
  await openWordWithHistory(page, {write: false});
  await openHistory(page);
  await expect(page.getByText(oldNote)).toBeVisible();
  await expect(page.getByRole('button', {name: /Restore|Undo/})).toHaveCount(0);
});

test('a late answer brings no buttons for another change', async ({page}) => {
  await openWordWithHistory(page, {newestIsSlow: true});
  await openHistory(page);
  await page.getByRole('dialog').getByRole('row').last().click();
  await expect(page.getByRole('button', {name: 'Restore this version'})).toBeVisible();

  await page.waitForFunction(() => (window as unknown as {slowAnswered?: boolean}).slowAnswered);
  await expect(page.getByRole('button', {name: 'Restore this version'})).toBeVisible();
  await expect(page.getByRole('button', {name: 'Undo this change'})).toBeHidden();
});
