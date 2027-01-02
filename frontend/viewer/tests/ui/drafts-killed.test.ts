import {expect, test as base, type BrowserContext, type Page} from '@playwright/test';

import {projectName} from '../../src/project/demo/demo-project-name';
import {DemoProjectPage} from './demo-project.page';
import {fakeProject, openHome} from './home-fakes';

// An app that is killed tells its page nothing, but Android hides it first.

const DATABASE = 'fw-lite-drafts';
/** The place of a word whose text finds only itself */
const OTHER_WORD = 9;

const test = base.extend<{openApp: () => Promise<BrowserContext>}>({
  /** Always the same device. Only Chromium can be crashed by a test. */
  openApp: async ({playwright, browserName, launchOptions, baseURL, viewport}, use, testInfo) => {
    test.skip(browserName !== 'chromium');
    const contexts: BrowserContext[] = [];
    await use(async () => {
      const context = await playwright.chromium.launchPersistentContext(testInfo.outputPath('device'), {...launchOptions, baseURL, viewport});
      await context.addInitScript(() => localStorage.setItem('isPlaywright', 'true'));
      contexts.push(context);
      return context;
    });
    await Promise.all(contexts.map((context) => context.close()));
  },
});

// Each test starts the browser more than once
test.beforeEach(() => test.slow());

async function crash(context: BrowserContext) {
  const closed = context.waitForEvent('close');
  const session = await context.newCDPSession(context.pages()[0]);
  void session.send('Browser.crash').catch(() => {});
  await closed;
}

async function openProject(context: BrowserContext, user?: string, prepare?: () => void) {
  const page = await context.newPage();
  if (user) await page.addInitScript((id) => sessionStorage.setItem('demo-user', id), user);
  if (prepare) await page.addInitScript(prepare);
  await new DemoProjectPage(page).goto();
  return page;
}

function newWord(page: Page) {
  const dialog = page.getByRole('dialog');
  const field = (id: string) => dialog.locator(`[data-field-id="${id}"] input`).first();
  return {dialog, form: field('lexemeForm'), gloss: field('gloss')};
}

async function openNewWord(page: Page) {
  await page.getByRole('button', {name: /new (word|entry)/i}).first().click();
  const ui = newWord(page);
  await expect(ui.form).toBeVisible();
  return ui;
}

async function typeWord(page: Page, word = 'zzunfinished') {
  const {form, gloss} = await openNewWord(page);
  await form.fill(word);
  await gloss.fill('half');
}

/** The dialog for a new meaning of the word at that place in the list */
async function openNewMeaning(page: Page, word = 0) {
  const project = new DemoProjectPage(page);
  await project.selectEntryByFilter((await project.api.getEntryAtIndex(word)).headword);
  await project.entryView.addSenseButton.click();
  const {dialog, gloss} = newWord(page);
  await expect(gloss).toBeVisible();
  return {dialog, gloss};
}

async function typeMeaning(page: Page, text: string, word = 0) {
  const {dialog, gloss} = await openNewMeaning(page, word);
  await gloss.fill(text);
  await page.keyboard.press('Escape');
  await expect(dialog).toBeHidden();
  await expect.poll(() => stored(page)).toContain(text);
}

function hide(page: Page) {
  return page.evaluate(() => {
    Object.defineProperty(document, 'visibilityState', {value: 'hidden', configurable: true});
    document.dispatchEvent(new Event('visibilitychange'));
  });
}

/** What is on the device, as the words in it */
function stored(page: Page) {
  return page.evaluate((name) => new Promise<string>((resolve, reject) => {
    const request = indexedDB.open(name);
    request.onerror = () => reject(new Error('IndexedDB failed'));
    request.onsuccess = () => {
      const database = request.result;
      if (!database.objectStoreNames.length) return resolve('');
      const all = database.transaction('drafts').objectStore('drafts').getAll();
      all.onsuccess = () => { database.close(); resolve(JSON.stringify(all.result)); };
    };
  }), DATABASE);
}

test('a half-filled new word is there again after the hidden app was killed', async ({openApp}) => {
  let app = await openApp();
  let page = await openProject(app);
  await typeWord(page);
  await hide(page);
  await page.waitForTimeout(300); // Android takes longer, but not always as long as the browser takes to write its storage
  await crash(app);

  app = await openApp();
  page = await openProject(app);
  const {dialog, form, gloss} = await openNewWord(page);
  await expect(form).toHaveValue('zzunfinished');
  await expect(gloss).toHaveValue('half');
  await expect(dialog.getByRole('status')).toContainText('Continuing your unfinished word');

  // and once thrown away it stays away
  await dialog.getByRole('button', {name: 'Cancel'}).click();
  await expect(dialog).toBeHidden();
  await expect.poll(() => stored(page)).not.toContain('zzunfinished');
  await crash(app);
  page = await openProject(await openApp());
  await expect((await openNewWord(page)).form).toHaveValue('');
});

test('a word that was brought back is there after a second kill too', async ({openApp}) => {
  let app = await openApp();
  let page = await openProject(app);
  await typeWord(page);
  await hide(page);
  await expect.poll(() => stored(page)).toContain('zzunfinished');
  for (let i = 0; i < 2; i++) {
    await crash(app);
    app = await openApp();
    page = await openProject(app);
  }
  await expect((await openNewWord(page)).form).toHaveValue('zzunfinished');
});

test('a comment is there again for its author after a crash in front, and for nobody else', async ({openApp}) => {
  async function openComments(app: BrowserContext, user: string) {
    const page = await openProject(app, user);
    await page.evaluate((id) => window.__PLAYWRIGHT_UTILS__.enableComments(id), user);
    await page.getByRole('row').filter({hasNotText: 'Add to dictionary'}).first().click();
    const start = page.getByRole('button', {name: 'Start a conversation', exact: true}).first();
    if (!await start.isVisible()) await page.getByRole('button', {name: /^Comments/}).click();
    await expect(start).toBeVisible();
    return {page, box: page.getByPlaceholder('Start a conversation…')};
  }
  let app = await openApp();
  const {page, box} = await openComments(app, 'one');
  await page.getByRole('button', {name: 'Start a conversation', exact: true}).first().click();
  await box.fill('zzcomment');
  await expect.poll(() => stored(page)).toContain('zzcomment');
  await crash(app);

  app = await openApp();
  const other = await openComments(app, 'two');
  await expect(other.page.getByRole('button', {name: 'Start a conversation', exact: true}).first()).toBeVisible();
  await expect(other.box).toBeHidden();
  await expect((await openComments(app, 'one')).box).toHaveValue('zzcomment');
});

test('a word is there again after its window was closed', async ({context}) => {
  const first = await openProject(context);
  await typeWord(first);
  await first.close({runBeforeUnload: true});
  await expect.poll(() => context.pages().length).toBe(0);
  await expect((await openNewWord(await openProject(context))).form).toHaveValue('zzunfinished');
});

/** As WebKit does to what a closing window writes */
function cutOffWrites(page: Page) {
  return page.evaluate(() => {
    const begin = IDBDatabase.prototype.transaction;
    IDBDatabase.prototype.transaction = function (...args: Parameters<typeof begin>) {
      const transaction = begin.apply(this, args);
      if (args[1] === 'readwrite') transaction.abort();
      return transaction;
    };
  });
}

test('what a closing window could not write to the database any more is there again, once', async ({context}) => {
  const first = await openProject(context);
  await cutOffWrites(first);
  await typeWord(first);
  await first.close({runBeforeUnload: true});
  await expect.poll(() => context.pages().length).toBe(0);

  const [second, third] = await Promise.all([openProject(context), openProject(context)]);
  const offered = await Promise.all([second, third].map(async (page) => (await openNewWord(page)).form.inputValue()));
  expect(offered.sort()).toEqual(['', 'zzunfinished']);
  // An open window has one too while it writes
  await expect.poll(() => second.evaluate(() => Object.keys(localStorage).filter((key) => key.startsWith('drafts-closing')))).toEqual([]);
});

test('a word discarded in a closing window stays away', async ({context}) => {
  const first = await openProject(context);
  await typeWord(first);
  await hide(first);
  await expect.poll(() => stored(first)).toContain('zzunfinished');
  await cutOffWrites(first);
  await newWord(first).dialog.getByRole('button', {name: 'Cancel'}).click();
  await expect(newWord(first).dialog).toBeHidden();
  await first.close({runBeforeUnload: true});
  await expect.poll(() => context.pages().length).toBe(0);
  await expect((await openNewWord(await openProject(context))).form).toHaveValue('');
});

test('a word stays in its window while that is open, and goes to one other window after it', async ({context}) => {
  const first = await openProject(context);
  await typeWord(first);
  await first.keyboard.press('Escape');
  await expect.poll(() => stored(first)).toContain('zzunfinished');
  const second = await openProject(context);
  const {dialog, form} = await openNewWord(second);
  await expect(form).toHaveValue('');
  await form.fill('zzsecond');
  await second.keyboard.press('Escape');
  await expect(dialog).toBeHidden();
  await expect.poll(() => stored(first)).toContain('zzsecond');
  expect(await stored(first)).toContain('zzunfinished');

  await first.reload();
  await expect((await openNewWord(first)).form).toHaveValue('zzunfinished');
  await first.keyboard.press('Escape');
  await first.goto('about:blank');
  await first.close();
  const [third, fourth] = await Promise.all([openProject(context), openProject(context)]);
  const offered = await Promise.all([third, fourth].map(async (page) => (await openNewWord(page)).form.inputValue()));
  expect(offered.sort()).toEqual(['', 'zzunfinished']);
});

test('a discarded word stays away after an immediate reload', async ({page}) => {
  await new DemoProjectPage(page).goto();
  await typeWord(page);
  await hide(page);
  await expect.poll(() => stored(page)).toContain('zzunfinished');
  await page.evaluate(() => {
    [...document.querySelectorAll<HTMLButtonElement>('[role=dialog] button')].find((button) => button.textContent?.trim() === 'Cancel')!.click();
    location.reload();
  });
  await page.waitForFunction(() => window.__PLAYWRIGHT_UTILS__?.demoApi && !document.querySelector('[role=dialog]'));
  await expect((await openNewWord(page)).form).toHaveValue('');
});

test('a discarded word stays away although the page from before a reload ended late', async ({context}) => {
  const page = await openProject(context);
  await typeWord(page);
  await page.keyboard.press('Escape');
  await expect.poll(() => stored(page)).toContain('zzunfinished');
  const other = await context.newPage();
  await other.goto('/');
  const session = await page.evaluate(() => sessionStorage.getItem('drafts-session'));
  await other.evaluate((name) => void navigator.locks.request(name, () => new Promise((resolve) => setTimeout(resolve, 1000))), `drafts:${session}`);

  await page.reload();
  await openNewWord(page);
  await newWord(page).dialog.getByRole('button', {name: 'Cancel'}).click();
  await page.reload();
  await expect((await openNewWord(page)).form).toHaveValue('');
});

test('a word waits for the user who typed it', async ({context}) => {
  const first = await openProject(context, 'one');
  await typeWord(first);
  await first.keyboard.press('Escape');
  await expect.poll(() => stored(first)).toContain('zzunfinished');
  await first.close();
  const second = await openProject(context, 'two');
  await expect((await openNewWord(second)).form).toHaveValue('');
  // also while that window is still open
  await expect((await openNewWord(await openProject(context, 'one'))).form).toHaveValue('zzunfinished');
});

test('a word from before somebody signed in is only theirs after that', async ({context}) => {
  const first = await openProject(context);
  await typeWord(first);
  await first.evaluate(() => sessionStorage.setItem('demo-user', 'one'));
  await first.reload();
  await expect((await openNewWord(first)).form).toHaveValue('zzunfinished');
  await first.keyboard.press('Escape');
  await expect.poll(() => stored(first)).toContain(':one');
  await first.close();
  await expect((await openNewWord(await openProject(context, 'two'))).form).toHaveValue('');
});

test('of two texts for the same meaning the later one is there', async ({context}) => {
  const [first, second] = [await openProject(context), await openProject(context)];
  await typeMeaning(first, 'zzearlier');
  await typeMeaning(second, 'zzlater');
  await second.close();
  await first.close();
  const third = await openProject(context);
  await expect((await openNewMeaning(third)).gloss).toHaveValue('zzlater');
});

test('of two texts for the same meaning the later one is there, also when the other window kept something else after it', async ({context}) => {
  const [first, second] = [await openProject(context), await openProject(context)];
  await typeMeaning(first, 'zzearlier');
  await typeMeaning(second, 'zzlater');
  await typeMeaning(first, 'zzotherword', OTHER_WORD);
  await second.close();
  await first.close();

  const third = await openProject(context);
  await expect((await openNewMeaning(third)).gloss).toHaveValue('zzlater');
});

test('the text of an open window stays when another one left some too', async ({context}) => {
  const [first, second] = [await openProject(context), await openProject(context)];
  await typeMeaning(second, 'zzother');
  await typeMeaning(first, 'zzown');
  await second.close();
  await first.reload();
  await first.waitForFunction(() => window.__PLAYWRIGHT_UTILS__?.demoApi);
  await expect((await openNewMeaning(first)).gloss).toHaveValue('zzown');
});

test('a meaning that is brought back says so', async ({context}) => {
  const first = await openProject(context);
  const {dialog} = await openNewMeaning(first);
  await expect(dialog.getByRole('status')).toBeHidden();
  await first.keyboard.press('Escape');
  await typeMeaning(first, 'zzhalf');
  await first.close();
  const brought = await openNewMeaning(await openProject(context));
  await expect(brought.gloss).toHaveValue('zzhalf');
  await expect(brought.dialog.getByRole('status')).toHaveText('Continuing your unfinished meaning.');
});

test('a word that is about to be lost with its project is told, and then gone', async ({context}) => {
  const first = await openProject(context, 'one');
  await typeWord(first);
  await first.keyboard.press('Escape');
  await expect.poll(() => stored(first)).toContain('zzunfinished');
  await first.close();

  const home = await context.newPage();
  await openHome(home, {local: [fakeProject('Demo', {code: projectName}), fakeProject('Another')]});
  await home.getByRole('link', {name: 'Demo'}).click({button: 'right'});
  await home.getByRole('menuitem', {name: 'Delete'}).click();
  const dialog = home.getByRole('alertdialog');
  await expect(dialog).toContainText("isn't saved in the project yet");
  await dialog.getByRole('switch').click();
  await dialog.getByRole('button', {name: 'Delete project'}).click();
  await expect(home.getByText(`(${projectName})`)).toHaveCount(0);
  await expect.poll(() => stored(home)).toBe('[]');
  await home.close();
  await expect((await openNewWord(await openProject(context, 'one'))).form).toHaveValue('');
});

test('a word nobody came back to for a month is dropped', async ({context}) => {
  const first = await openProject(context);
  await typeWord(first);
  await first.keyboard.press('Escape');
  await expect.poll(() => stored(first)).toContain('zzunfinished');
  await first.close();
  const later = await context.newPage();
  await later.clock.install({time: Date.now() + 31 * 24 * 60 * 60 * 1000});
  await new DemoProjectPage(later).goto();
  await expect((await openNewWord(later)).form).toHaveValue('');
  expect(await stored(later)).toBe('[]');
});

test('a text is dropped after a month although others were typed since', async ({context}) => {
  const DAY = 24 * 60 * 60 * 1000;
  const start = Date.now();
  async function openAfter(days: number) {
    const page = await context.newPage();
    await page.clock.install({time: start + days * DAY});
    await new DemoProjectPage(page).goto();
    return page;
  }
  const first = await openProject(context);
  await typeMeaning(first, 'zzold');
  await first.close();
  const second = await openAfter(20);
  await typeMeaning(second, 'zzrecent', OTHER_WORD);
  expect(await stored(second)).toContain('zzold');
  await second.close();
  const third = await openAfter(40);
  await expect((await openNewMeaning(third, OTHER_WORD)).gloss).toHaveValue('zzrecent');
  await third.keyboard.press('Escape');
  await expect((await openNewMeaning(third)).gloss).toHaveValue('');
  expect(await stored(third)).not.toContain('zzold');
});

const broken: Record<string, () => void> = {
  missing: () => { Reflect.deleteProperty(window, 'indexedDB'); Reflect.deleteProperty(Window.prototype, 'indexedDB'); },
  refusing: () => { IDBFactory.prototype.open = () => { throw new DOMException('refused', 'SecurityError'); }; },
  silent: () => { IDBFactory.prototype.open = () => new EventTarget() as IDBOpenDBRequest; },
};
for (const [how, prepare] of Object.entries(broken)) {
  test(`with a ${how} database a word still survives a reload`, async ({context}) => {
    const page = await openProject(context, undefined, prepare);
    await typeWord(page);
    await page.reload();
    await expect((await openNewWord(page)).form).toHaveValue('zzunfinished');
  });
}

test('what a slow database gives too late is there the next time', async ({context}) => {
  const first = await openProject(context);
  await typeMeaning(first, 'zzlate');
  await first.close();
  const slow = await openProject(context, undefined, () => {
    const open = IDBFactory.prototype.open;
    IDBFactory.prototype.open = function (...args) {
      const request = open.apply(this, args);
      const late = {get result() { return request.result; }} as IDBOpenDBRequest;
      request.onsuccess = (event) => setTimeout(() => {
        late.onsuccess!.call(late, event);
        setTimeout(() => (document.body.dataset.databaseOpen = 'true'), 500);
      }, 12_000);
      return late;
    };
  });
  const {dialog, gloss} = await openNewMeaning(slow, OTHER_WORD);
  await expect(slow.locator('body')).not.toHaveAttribute('data-database-open');
  await gloss.fill('zztyped');
  await expect(slow.locator('body')).toHaveAttribute('data-database-open', 'true', {timeout: 20_000});
  await slow.keyboard.press('Escape');
  await expect(dialog).toBeHidden();
  await slow.waitForTimeout(500);
  await slow.close();
  const third = await openProject(context);
  await expect((await openNewMeaning(third)).gloss).toHaveValue('zzlate');
  await third.keyboard.press('Escape');
  await expect((await openNewMeaning(third, OTHER_WORD)).gloss).toHaveValue('zztyped');
});

test('on a full device a word still survives a reload, and the next one that fits is kept', async ({context, browserName}) => {
  test.skip(browserName !== 'chromium');
  const page = await openProject(context);
  const session = await context.newCDPSession(page);
  const {origin} = new URL(page.url());
  await session.send('Storage.overrideQuotaForOrigin', {origin, quotaSize: 1});
  const warned = page.waitForEvent('console', (message) => message.text().includes('Drafts cannot be kept'));
  await typeWord(page);
  await page.keyboard.press('Escape');
  await warned;
  expect(await stored(page)).not.toContain('zzunfinished');
  await session.send('Storage.overrideQuotaForOrigin', {origin});
  await page.reload();
  const {form} = await openNewWord(page);
  await expect(form).toHaveValue('zzunfinished');
  await form.fill('zzfits');
  await page.keyboard.press('Escape');
  await expect.poll(() => stored(page)).toContain('zzfits');
});
