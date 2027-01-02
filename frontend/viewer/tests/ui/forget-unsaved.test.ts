import {expect, test, type BrowserContext, type Locator, type Page} from '@playwright/test';

import {projectName} from '../../src/project/demo/demo-project-name';
import {find, openPage} from './add-words.page';
import {fakeProject, openHome} from './home-fakes';

// Each test loads the app several times
test.beforeEach(() => test.slow());

const added = async (page: Page) => (await find(page, ({lexemeForm}) => !!lexemeForm.seh?.startsWith('zz'))).map(({lexemeForm}) => lexemeForm.seh);

async function openProject(context: BrowserContext, user?: string) {
  const page = await context.newPage();
  if (user) await page.addInitScript((id) => sessionStorage.setItem('demo-user', id), user);
  return page;
}

/**
 * The demo starts anew with each page, so it is like a project that was downloaded again. Loaded once only, or what the
 * first load saves would be gone.
 */
async function openAgain(context: BrowserContext, user?: string) {
  const page = await openProject(context, user);
  await page.goto('/testing/project-view/add-words');
  await page.waitForFunction(() => window.__PLAYWRIGHT_UTILS__?.demoApi);
  return {page, word: page.getByRole('textbox', {name: /^Word /})};
}

/** One word that can't be saved, and one that is half typed */
async function leaveWords(context: BrowserContext, user?: string) {
  const page = await openProject(context, user);
  const {word, gloss, card} = await openPage(page, true);
  await page.evaluate(() => { window.__PLAYWRIGHT_UTILS__.demoApi.createEntry = () => Promise.reject(new Error('refused')); });
  await word.fill('zzkali');
  await word.press('Enter');
  await gloss.press('Enter');
  await expect(card).toHaveAttribute('data-status', 'failed');
  await word.fill('zzhalf');
  await page.close();
}

async function openHomeWithDemo(context: BrowserContext) {
  const page = await context.newPage();
  const code = projectName;
  await openHome(page, {local: [fakeProject('Demo', {code}), fakeProject('Another')]});
  return page;
}

async function askToDelete(page: Page, name: string) {
  await page.getByRole('link', {name}).click({button: 'right'});
  await page.getByRole('menuitem', {name: 'Delete'}).click();
  return page.getByRole('alertdialog');
}

/** Until the project is gone from the list. It stops being a link as soon as the deletion begins, long before what isn't saved is gone too. */
async function confirmDeletion(page: Page, dialog: Locator) {
  const row = page.getByText(`(${projectName})`);
  await expect(row).toHaveCount(1);
  await dialog.getByRole('switch').click();
  await dialog.getByRole('button', {name: 'Delete project'}).click();
  await expect(row).toHaveCount(0);
}

/** As a dialog leaves it when the app stops */
async function leaveRecording(context: BrowserContext, user?: string) {
  const {page} = await openAgain(context, user);
  await page.evaluate(([project, user]) => new Promise<void>((resolve, reject) => {
    const request = indexedDB.open('fw-lite-unsaved-audio', 1);
    request.onupgradeneeded = () => request.result.createObjectStore('audio', {keyPath: 'id'});
    request.onerror = () => reject(new Error('IndexedDB failed'));
    request.onsuccess = () => {
      const transaction = request.result.transaction('audio', 'readwrite');
      transaction.objectStore('audio').put({id: 'recording', project, user, place: 'x', label: 'zzkali', keptAt: Date.now(), name: 'word.wav', type: 'audio/wav', content: new ArrayBuffer(8)});
      transaction.oncomplete = () => { request.result.close(); resolve(); };
    };
  }), [`crdt:${projectName}`, user]);
  await page.close();
}

const audioMessage = (page: Page) => page.getByText('Audio was not saved: zzkali');

const WARNING = 'Some of what was typed or recorded';

test('what is not saved yet is named before its project is deleted, and does not come back in a new copy', async ({context}) => {
  await leaveWords(context);
  const home = await openHomeWithDemo(context);
  const dialog = await askToDelete(home, 'Demo');
  await expect(dialog).toContainText(WARNING);
  await confirmDeletion(home, dialog);
  await home.close();

  const {page, word} = await openAgain(context);
  await page.waitForTimeout(1500);
  expect(await added(page)).toEqual([]);
  await expect(word).toHaveValue('');
});

test('it does not come back either when the window was closed during the deletion', async ({context}) => {
  await leaveWords(context);
  const home = await openHomeWithDemo(context);
  await home.evaluate(() => window.fakeHome.hold.push('deleteProject'));
  const dialog = await askToDelete(home, 'Demo');
  await dialog.getByRole('switch').click();
  await dialog.getByRole('button', {name: 'Delete project'}).click();
  await expect.poll(() => home.evaluate(() => window.fakeHome.calls)).toContain(`deleteProject:${projectName}`);
  await home.close();
  const later = await context.newPage();
  await openHome(later, {local: [fakeProject('Another')]});
  await expect(later.getByRole('link', {name: 'Another'})).toBeVisible();
  await later.close();

  const {page, word} = await openAgain(context);
  await page.waitForTimeout(1500);
  expect(await added(page)).toEqual([]);
  await expect(word).toHaveValue('');
});

test('nothing is said about a project without unsaved text, and keeping the project keeps the text', async ({context}) => {
  await leaveWords(context);
  const home = await openHomeWithDemo(context);
  let dialog = await askToDelete(home, 'Another');
  await expect(dialog).toContainText('Are you sure');
  await expect(dialog).not.toContainText(WARNING);
  await dialog.getByRole('button', {name: 'Don\'t delete'}).click();
  dialog = await askToDelete(home, 'Demo');
  await expect(dialog).toContainText(WARNING);
  await dialog.getByRole('button', {name: 'Don\'t delete'}).click();
  await home.close();

  const {page, word} = await openAgain(context);
  await expect.poll(() => added(page)).toEqual(['zzkali']);
  await expect(word).toHaveValue('zzhalf');
});

test('another user of the device neither sees nor saves it, and its owner still can', async ({context}) => {
  await leaveWords(context, 'first-user');
  const other = await openAgain(context, 'second-user');
  await other.page.waitForTimeout(1500);
  expect(await added(other.page)).toEqual([]);
  await expect(other.word).toHaveValue('');
  await other.page.close();

  const owner = await openAgain(context, 'first-user');
  await expect.poll(() => added(owner.page)).toEqual(['zzkali']);
  await expect(owner.word).toHaveValue('zzhalf');
});

test('a recording that is not saved yet belongs to its user and goes with its project', async ({context}) => {
  await leaveRecording(context, 'first-user');
  const other = await openAgain(context, 'second-user');
  await other.page.waitForTimeout(1500);
  await expect(audioMessage(other.page)).toBeHidden();
  await other.page.close();
  const owner = await openAgain(context, 'first-user');
  await expect(audioMessage(owner.page)).toBeVisible();
  await owner.page.close();

  const home = await openHomeWithDemo(context);
  const dialog = await askToDelete(home, 'Demo');
  await expect(dialog).toContainText(WARNING);
  await confirmDeletion(home, dialog);
  await home.close();
  const again = await openAgain(context, 'first-user');
  await again.page.waitForTimeout(1500);
  await expect(audioMessage(again.page)).toBeHidden();
});
