import {expect, test, type Page} from '@playwright/test';
import type * as Notifications from '$lib/notifications/notifications';
import type {ICreateEntryOptions, IEntry} from '$lib/dotnet-types';
import type {IHistoryServiceJsInvokable} from '$lib/dotnet-types/generated-types/FwLiteShared/Services/IHistoryServiceJsInvokable';
import type {IProjectEvent} from '$lib/dotnet-types/generated-types/FwLiteShared/Events/IProjectEvent';
import {FwEventType} from '$lib/dotnet-types/generated-types/FwLiteShared/Events/FwEventType';
import {SyncStatus} from '$lib/dotnet-types/generated-types/LexCore/Sync/SyncStatus';
import {ProjectDataFormat} from '$lib/dotnet-types/generated-types/MiniLcm/Models/ProjectDataFormat';
import {DemoProjectPage} from './demo-project.page';

// The demo has no history, like a FieldWorks project, so this restores the copy on the screen
test('an entry deleted while it is open can be restored', async ({page}) => {
  const projectPage = new DemoProjectPage(page);
  await projectPage.goto();
  const {entryId, headword} = await projectPage.api.getEntryWithEnglishGloss();
  await projectPage.selectEntryByFilter(headword);

  await page.evaluate((id) => window.__PLAYWRIGHT_UTILS__.demoApi.deleteEntry(id), entryId);
  await expect(page.getByText(/This word was deleted/)).toBeVisible();
  await page.getByRole('button', {name: 'Restore'}).click();

  await expect(page.getByText(/This word was deleted/)).toBeHidden();
  expect(await page.evaluate((id) => window.__PLAYWRIGHT_UTILS__.demoApi.getEntry(id), entryId)).toBeTruthy();
});

/** Deletes the entry and gives the demo a history that can bring it back as it was then. */
async function deleteWithHistory(page: Page, entryId: string, {synced = true} = {}) {
  await page.evaluate(async ({id, synced}) => {
    const {demoApi, setHistoryService} = window.__PLAYWRIGHT_UTILS__;
    const saved = structuredClone((await demoApi.getEntry(id))!);
    let deleted = true;
    window.addEventListener('deletion-sent', () => synced = true);
    // Do what the backend does with a deleted entry
    const [getEntry, updateEntry] = [demoApi.getEntry.bind(demoApi), demoApi.updateEntry.bind(demoApi)];
    demoApi.getEntry = async (entryId) => deleted && entryId === id ? undefined! : getEntry(entryId);
    demoApi.updateEntry = (before, after) => deleted ? Promise.reject(new Error('Not found')) : updateEntry(before, after);
    setHistoryService({
      getDeletedEntry: () => Promise.resolve(deleted ? {entry: saved, deletionSynced: synced} : undefined),
      restoreEntry: async () => {
        deleted = false;
        return {entry: await demoApi.createEntry(structuredClone(saved), {} as ICreateEntryOptions), leftOut: []};
      },
    } as unknown as IHistoryServiceJsInvokable);
    await demoApi.deleteEntry(id);
  }, {id: entryId, synced});
}

/** What the backend does when a sync has sent the deletion */
async function sendDeletion(page: Page) {
  await page.evaluate(({type, projectEvent, status, dataFormat}) => {
    window.dispatchEvent(new Event('deletion-sent'));
    const {projectName} = window.__PLAYWRIGHT_UTILS__.demoApi as unknown as {projectName: string};
    window.lexbox.EventBus!.notifyEvent({
      type: projectEvent, isGlobal: true,
      project: {name: projectName, dataFormat},
      event: {type, isGlobal: false, status},
    } as IProjectEvent);
  }, {type: FwEventType.Sync, projectEvent: FwEventType.ProjectEvent, status: SyncStatus.Success, dataFormat: ProjectDataFormat.Harmony});
}

function notSaved(page: Page) {
  return page.locator('[data-sonner-toast]').filter({hasText: /Some of your last changes to ".+" were not saved|(removed or moved|deleted) while you were changing it/});
}

test('text that was typed but not saved when the entry was deleted is kept', async ({page}) => {
  const projectPage = new DemoProjectPage(page);
  await projectPage.goto();
  const {entryId, headword} = await projectPage.api.getEntryWithEnglishGloss();
  await projectPage.selectEntryByFilter(headword);
  const note = page.locator('[data-field-id="note"] [contenteditable="true"]').first();
  await note.click();
  await page.keyboard.press('End');
  await page.keyboard.type('typed-unsaved');
  await expect(note).toContainText('typed-unsaved');

  await deleteWithHistory(page, entryId);
  await expect(page.getByText(/This word was deleted/)).toBeVisible();
  await page.getByRole('button', {name: 'Restore'}).click();

  await expect(page.getByText(/This word was deleted/)).toBeHidden();
  await expect(note).toContainText('typed-unsaved');
  await expect.poll(() => page.evaluate(async (id) => JSON.stringify((await window.__PLAYWRIGHT_UTILS__.demoApi.getEntry(id))?.note), entryId))
    .toContain('typed-unsaved');
  await expect(notSaved(page)).toHaveCount(0);
});

test('only what was saved by restoring the entry is no longer reported as not saved', async ({page}) => {
  const projectPage = new DemoProjectPage(page);
  await projectPage.goto();
  const {entryId, headword} = await projectPage.api.getEntryWithEnglishGloss();
  await projectPage.selectEntryByFilter(headword);

  // Typed in a meaning that is deleted elsewhere, so restoring the entry doesn't save it
  await page.locator('[data-field-id="gloss"] input').first().fill('lost-gloss');
  await page.evaluate(async (id) => {
    const {demoApi} = window.__PLAYWRIGHT_UTILS__;
    await demoApi.deleteSense(id, (await demoApi.getEntry(id))!.senses[0].id);
  }, entryId);
  await expect(notSaved(page)).toContainText('lost-gloss');

  const note = page.locator('[data-field-id="note"] [contenteditable="true"]').first();
  await note.click();
  await page.keyboard.type('typed-unsaved');
  await deleteWithHistory(page, entryId);
  await expect(page.getByText(/This word was deleted/)).toBeVisible();
  await projectPage.entriesList.searchInput.click(); // leaving the field saves it
  await expect(notSaved(page)).toHaveCount(2);

  await page.getByRole('button', {name: 'Restore'}).click();
  await expect(notSaved(page)).toHaveCount(1);
  await expect(notSaved(page)).toContainText('lost-gloss');
});

/** The entry is back, and says so, long before the answer comes */
async function answerRestoreLate(page: Page) {
  await page.evaluate(() => {
    const api = window.__PLAYWRIGHT_UTILS__.demoApi;
    const createEntry = api.createEntry.bind(api);
    api.createEntry = async (...args) => {
      const entry = await createEntry(...args);
      await new Promise<void>((resolve) => window.addEventListener('test-answer', () => resolve()));
      return entry;
    };
  });
}

/** Within the app: a reload would start a new demo project */
async function openEntry(page: Page, id: string) {
  await page.evaluate((id) => {
    history.pushState({}, '', `/testing/project-view/browse?entryId=${id}&entryOpen=true`);
    window.dispatchEvent(new PopStateEvent('popstate'));
  }, id);
}

/** The view gets the entry late the next time */
async function holdNextGetEntry(page: Page, id: string) {
  await page.evaluate((id) => {
    const api = window.__PLAYWRIGHT_UTILS__.demoApi;
    const getEntry = api.getEntry.bind(api);
    let isHeld = false;
    window.addEventListener('test-answer', () => isHeld = true, {once: true});
    api.getEntry = async (entryId) => {
      const isNext = isHeld && entryId === id;
      if (isNext) isHeld = false;
      const entry = await getEntry(entryId);
      if (isNext) await new Promise<void>((resolve) => window.addEventListener('test-loaded', () => resolve()));
      return entry;
    };
  }, id);
}

test('nothing can be typed until the text that was typed before the deletion is back too', async ({page}) => {
  const projectPage = new DemoProjectPage(page);
  await projectPage.goto();
  const {entryId, headword} = await projectPage.api.getEntryWithEnglishGloss();
  await projectPage.selectEntryByFilter(headword);
  const lexeme = await projectPage.entryView.getLexemeInput();
  const saved = await projectPage.api.getEntryLexeme(entryId);
  await lexeme.fill('typed-unsaved');
  await deleteWithHistory(page, entryId);
  await answerRestoreLate(page);
  await page.getByRole('button', {name: 'Restore'}).click();
  await expect.poll(() => projectPage.api.getEntryLexeme(entryId)).toBe(saved);
  await page.waitForTimeout(600); // the demo takes 300 ms to load
  await expect(lexeme).toHaveAttribute('readonly');
  await expect(lexeme).toHaveValue('typed-unsaved');

  await page.evaluate(() => window.dispatchEvent(new Event('test-answer')));
  await expect(lexeme).not.toHaveAttribute('readonly');
  await expect(lexeme).toHaveValue('typed-unsaved');
  expect(await projectPage.api.getEntryLexeme(entryId)).toBe('typed-unsaved');
});

test('nothing can be typed until then either after leaving the entry and coming back', async ({page}) => {
  const projectPage = new DemoProjectPage(page);
  await projectPage.goto();
  const {entryId, headword} = await projectPage.api.getEntryWithEnglishGloss();
  const {id: otherId} = await projectPage.api.createEntryWithForms({seh: 'qother'});
  await projectPage.selectEntryByFilter(headword);
  const lexeme = await projectPage.entryView.getLexemeInput();
  await lexeme.fill('typed-unsaved');
  await deleteWithHistory(page, entryId);
  await answerRestoreLate(page);
  await page.getByRole('button', {name: 'Restore'}).click();
  await expect.poll(() => projectPage.api.getEntryLexeme(entryId)).toBeTruthy();

  await openEntry(page, otherId);
  await expect(lexeme).toHaveValue('qother');
  await expect(lexeme).not.toHaveAttribute('readonly');
  await openEntry(page, entryId);
  await expect(lexeme).not.toHaveValue('qother');
  await expect(lexeme).toHaveAttribute('readonly');

  // Also while the text is on its way to the screen
  await holdNextGetEntry(page, entryId);
  await page.evaluate(() => window.dispatchEvent(new Event('test-answer')));
  await expect.poll(() => projectPage.api.getEntryLexeme(entryId)).toBe('typed-unsaved');
  await expect(lexeme).toHaveAttribute('readonly');
  await page.evaluate(() => window.dispatchEvent(new Event('test-loaded')));
  await expect(lexeme).not.toHaveAttribute('readonly');
  await expect(lexeme).toHaveValue('typed-unsaved');
});

test('an entry that was deleted before it is opened can be restored', async ({page}) => {
  const projectPage = new DemoProjectPage(page);
  await projectPage.goto();
  const {entryId, headword} = await projectPage.api.getEntryWithEnglishGloss();
  await projectPage.selectEntryByFilter(headword);
  await page.getByRole('button', {name: 'Dashboard'}).click();
  await expect(page).not.toHaveURL(/entryId=/);
  await deleteWithHistory(page, entryId);
  await page.goBack();

  await expect(page.getByText(/This word was deleted/)).toBeVisible();
  await expect(page.getByRole('heading', {name: headword})).toBeVisible();
  await expect(page.getByText(/may be gone/)).toBeVisible();
  await page.getByRole('button', {name: 'Restore'}).click();

  await expect(page.getByText(/This word was deleted/)).toBeHidden();
  await projectPage.entryView.waitForEntryLoaded();
});

for (const opened of ['before', 'after']) {
  test(`the note about FieldWorks appears once a sync has sent the deletion of an entry opened ${opened} it`, async ({page}) => {
    const projectPage = new DemoProjectPage(page);
    await projectPage.goto();
    const {entryId, headword} = await projectPage.api.getEntryWithEnglishGloss();
    await projectPage.selectEntryByFilter(headword);
    if (opened === 'after') await page.getByRole('button', {name: 'Dashboard'}).click();
    await deleteWithHistory(page, entryId, {synced: false});
    if (opened === 'after') await page.goBack();

    const restore = page.getByRole('button', {name: 'Restore'});
    await expect(restore).toBeVisible();
    await expect(page.getByText(/may be gone/)).toBeHidden();
    await restore.focus();

    await sendDeletion(page);
    await expect(page.getByText(/may be gone/)).toBeVisible();
    await expect(restore).toBeFocused();
  });
}

/** Deletes through the menu of the word's row */
async function deleteFromList(page: Page, projectPage: DemoProjectPage, headword: string) {
  await projectPage.entriesList.filterByText(headword);
  await projectPage.entriesList.entryWithText(headword).click({button: 'right'});
  await page.getByRole('menuitem', {name: 'Delete word'}).click();
  await page.getByRole('alertdialog').getByRole('button', {name: /^Delete/}).click();
}

function notice(page: Page) {
  return page.locator('[data-sonner-toast]').filter({hasText: 'was deleted'});
}

test('a word deleted from the list can be restored from the notice, also on another page', async ({page}) => {
  const projectPage = new DemoProjectPage(page);
  await projectPage.goto();
  const {id} = await projectPage.api.createEntryWithForms({seh: 'qdeleted'});
  await deleteFromList(page, projectPage, 'qdeleted');
  await expect(notice(page)).toContainText('qdeleted');
  await expect(projectPage.entriesList.entryRows.filter({hasText: 'qdeleted', hasNotText: 'Add to dictionary'})).toHaveCount(0);
  const stored = () => page.evaluate(async id => (await window.__PLAYWRIGHT_UTILS__.demoApi.getEntry(id))?.lexemeForm.seh, id);
  expect(await stored()).toBeUndefined();

  await page.getByRole('button', {name: 'Dashboard'}).click();
  await notice(page).getByRole('button', {name: 'Restore'}).dblclick();
  await expect(notice(page)).toHaveCount(0);
  await expect(page.getByText(/qdeleted.* was restored/)).toHaveCount(1);
  expect(await stored()).toBe('qdeleted');
  await page.getByRole('button', {name: 'Browse'}).click();
  await projectPage.entriesList.filterByText('qdeleted');
  await expect(projectPage.entriesList.entryWithText('qdeleted')).toBeVisible();
});

test('the notice goes when the word is restored elsewhere, and when the project is closed', async ({page}) => {
  const projectPage = new DemoProjectPage(page);
  await projectPage.goto();
  for (const word of ['qnoticea', 'qnoticeb']) await projectPage.api.createEntryWithForms({seh: word});
  await projectPage.selectEntryByFilter('qnoticea');
  await deleteFromList(page, projectPage, 'qnoticea');
  await expect(notice(page)).toBeVisible();
  await page.locator('header, [role="alert"]').getByRole('button', {name: 'Restore'}).first().click();
  await expect(notice(page)).toHaveCount(0);

  await deleteFromList(page, projectPage, 'qnoticeb');
  await expect(notice(page)).toBeVisible();
  await page.getByRole('button', {name: 'Close dictionary'}).click();
  await expect(notice(page)).toHaveCount(0);
});

test('each deletion keeps its notice without a history, and it goes when another window restores the word', async ({page}) => {
  const projectPage = new DemoProjectPage(page);
  await projectPage.goto();
  await projectPage.api.createEntryWithForms({seh: 'qnoticea'});
  const {id} = await projectPage.api.createEntryWithForms({seh: 'qnoticeb'});
  for (const word of ['qnoticea', 'qnoticeb']) {
    await deleteFromList(page, projectPage, word);
    await expect(notice(page).filter({hasText: word})).toBeVisible();
  }
  await expect(notice(page)).toHaveCount(2);

  await page.evaluate(id => window.__PLAYWRIGHT_UTILS__.demoApi.createEntry({
    id, lexemeForm: {seh: 'qnoticeb'}, citationForm: {}, literalMeaning: {}, note: {}, morphType: 'Stem', homographNumber: 0,
    senses: [], components: [], complexForms: [], complexFormTypes: [], variantOf: [], variants: [], publishIn: [],
  } as unknown as IEntry, {} as ICreateEntryOptions), id);
  await expect(notice(page)).toHaveCount(1);
  await expect(notice(page)).toContainText('qnoticea');
});

const words = ['qpilea', 'qpileb', 'qpilec', 'qpiled', 'qpilee', 'qpilef'];

/** What the deletion of each word shows, without a dialog for each: a slow WebKit takes about 5 seconds for one */
async function showNotices(page: Page, headwords: string[]) {
  await page.evaluate(async (headwords) => {
    // The address that the app itself uses: after an edit the dev server adds a time to it, and another address is another module
    const [path] = /\/src\/lib\/notifications\/notifications\.ts[^"]*/.exec(await (await fetch('/src/lib/restore/deleted-notice.ts')).text())!;
    const notifications = await import(/* @vite-ignore */ path) as typeof Notifications;
    for (const word of headwords) notifications.AppNotification.displayAction(`\u2068${word}\u2069 was deleted`, {label: 'Restore', callback: () => {}}, {spread: true});
  }, headwords);
  await expect(notice(page).filter({hasText: headwords.at(-1)})).toBeVisible();
}

for (const [device, viewport] of Object.entries({'a phone': {width: 390, height: 844}, 'a desktop': {width: 1280, height: 720}})) {
  test.describe(`several deleted words on ${device}`, () => {
    test.use({viewport, hasTouch: device === 'a phone'});

    test('the next word can be deleted under the notices of the ones before', async ({page}) => {
      const projectPage = new DemoProjectPage(page);
      await projectPage.goto();
      await projectPage.api.createEntryWithForms({seh: 'qpilef'});
      await showNotices(page, words.slice(0, 5));
      // Fails if the notices lie over the button of the dialog
      await deleteFromList(page, projectPage, 'qpilef');
      await expect(notice(page)).toHaveCount(6);
      await expect(notice(page).filter({hasText: 'qpilef'})).toHaveAttribute('data-visible', 'true');
    });

    test('can all be read without opening a pile of notices first', async ({page}, testInfo) => {
      await new DemoProjectPage(page).goto();
      await showNotices(page, words);
      await page.mouse.move(0, 0);

      for (const word of words) {
        const itsNotice = notice(page).filter({hasText: word});
        await expect(itsNotice).toHaveAttribute('data-visible', 'true');
        await expect(itsNotice.getByText(word)).toBeInViewport({ratio: 1});
        await expect(itsNotice.getByRole('button', {name: 'Restore'})).toBeInViewport({ratio: 1});
      }
      await testInfo.attach('notices', {body: await page.screenshot(), contentType: 'image/png'});
    });

    test('the one deleted first can be restored under the notices of the others', async ({page}) => {
      const projectPage = new DemoProjectPage(page);
      await projectPage.goto();
      const {id} = await projectPage.api.createEntryWithForms({seh: 'qpilea'});
      await deleteFromList(page, projectPage, 'qpilea');
      await expect(notice(page)).toHaveCount(1);
      await showNotices(page, words.slice(1));
      await page.mouse.move(0, 0);

      // Fails if another notice lies over the button
      await notice(page).filter({hasText: 'qpilea'}).getByRole('button', {name: 'Restore'}).click();
      await expect(notice(page).filter({hasText: 'qpilea'})).toHaveCount(0);
      await expect(notice(page)).toHaveCount(5);
      expect(await page.evaluate(id => window.__PLAYWRIGHT_UTILS__.demoApi.getEntry(id), id)).toBeTruthy();
    });

    test('are a pile again while a dialog is open, so that it can be used', async ({page}) => {
      const projectPage = new DemoProjectPage(page);
      await projectPage.goto();
      await projectPage.entriesList.filterByText('qpilee');
      await showNotices(page, words.slice(0, 4));
      await page.mouse.move(0, 0);
      await expect(notice(page).filter({hasText: 'qpilea'})).toHaveAttribute('data-expanded', 'true');

      await page.getByText('Add to dictionary').click();
      const dialog = page.getByRole('dialog', {name: /New word/i});
      // Fails if a notice lies over it
      await dialog.locator('[data-field-id="gloss"] input').first().click();
      await expect(notice(page).filter({hasText: 'qpilea'})).toHaveAttribute('data-expanded', 'false');
      await page.keyboard.press('Escape');
      await expect(notice(page).filter({hasText: 'qpilea'})).toHaveAttribute('data-expanded', 'true');
    });
  });
}

test.describe('on a phone', () => {
  test.use({viewport: {width: 390, height: 844}});

  test('a link to a word that is not in the project says so and can be closed', async ({page}) => {
    const projectPage = new DemoProjectPage(page);
    await projectPage.goto();
    const {headword} = await projectPage.api.getEntryWithEnglishGloss();
    await projectPage.entriesList.filterByText(headword);
    await projectPage.entriesList.entryWithText(headword).click();
    await expect(page).toHaveURL(/entryId=/);
    await page.goto(page.url().replace(/entryId=[^&]+/, 'entryId=11111111-1111-4111-8111-111111111111'));

    await expect(page.getByText('Word not found')).toBeVisible();
    await page.getByRole('button', {name: 'Close'}).click();
    await expect(projectPage.entriesList.entryRows.first()).toBeVisible();
    await expect(page.getByText('Word not found')).toBeHidden();
  });
});

test('a deleted word gets no new conversation', async ({page}) => {
  const projectPage = new DemoProjectPage(page);
  await projectPage.goto();
  await page.evaluate(async () => {
    const {demoApi, setWrite} = window.__PLAYWRIGHT_UTILS__;
    const supportedFeatures = demoApi.supportedFeatures.bind(demoApi);
    demoApi.supportedFeatures = async () => ({...await supportedFeatures(), comments: true, commentWrite: true});
    await setWrite(true);
  });
  const {entryId, headword} = await projectPage.api.getEntryWithEnglishGloss();
  await projectPage.selectEntryByFilter(headword);
  await page.getByRole('button', {name: /^Comments/}).first().click();
  const start = page.getByRole('button', {name: 'Start a conversation'});
  await expect(start).toBeVisible();
  await page.evaluate((id) => window.__PLAYWRIGHT_UTILS__.demoApi.deleteEntry(id), entryId);
  await expect(page.getByText(/This word was deleted/)).toBeVisible();
  await expect(start).toBeHidden();
  await expect(page.getByRole('heading', {name: 'Comments'})).toBeVisible();
  await page.getByRole('button', {name: 'Restore'}).click();
  await expect(start).toBeVisible();
});
