import {expect, test, type BrowserContext, type Page} from '@playwright/test';
import {UserProjectRole} from '$lib/dotnet-types/generated-types/LcmCrdt/UserProjectRole';
import {find, openPage, say} from './add-words.page';

// Windows share what the device keeps. Each demo has its own dictionary.
const added = async (page: Page) => (await find(page, ({lexemeForm}) => !!lexemeForm.seh?.startsWith('zz')))
  .map(({lexemeForm, senses}) => [lexemeForm.seh, senses[0]?.gloss.en]).sort();

async function openWindow(context: BrowserContext) {
  const page = await context.newPage();
  return {page, ...await openPage(page, true)};
}

test('each window adds the text that was typed in it', async ({context}) => {
  const [a, b] = [await openWindow(context), await openWindow(context)];
  await a.word.fill('zzkali');
  await b.word.fill('zzmwezi');
  for (const [ui, gloss] of [[a, 'fierce'], [b, 'moon']] as const) {
    await ui.word.press('Enter');
    await ui.gloss.fill(gloss);
    await ui.gloss.press('Enter');
  }
  await expect.poll(() => added(a.page)).toEqual([['zzkali', 'fierce']]);
  await expect.poll(() => added(b.page)).toEqual([['zzmwezi', 'moon']]);
});

test('a saved word does not turn into the one of another window', async ({context}) => {
  const [a, b] = [await openWindow(context), await openWindow(context)];
  await a.word.fill('zzkali');
  await a.word.press('Enter');
  await expect(a.card).toHaveAttribute('data-status', 'saved');
  await b.word.fill('zzmwezi');
  await a.gloss.fill('fierce');
  await a.gloss.press('Enter');
  await expect.poll(() => added(a.page)).toEqual([['zzkali', 'fierce']]);
  await expect(b.word).toHaveValue('zzmwezi');
});

test('half-typed text stays in its window until that is closed', async ({context}) => {
  const a = await openWindow(context);
  await a.word.fill('zzkal');
  const b = await openWindow(context);
  await expect(b.word).toBeVisible();
  await b.page.waitForTimeout(4000); // longer than a window that is closing is waited for
  await expect(b.word).toHaveValue('');
  await b.word.fill('zzmwe');
  await a.page.reload();
  await expect(a.word).toHaveValue('zzkal');
  await b.page.reload();
  await expect(b.word).toHaveValue('zzmwe');
  await a.page.close();
  await b.page.close();
  const c = await openWindow(context);
  await expect(c.word).toHaveValue(/^zz(kal|mwe)$/);
  const first = await c.word.inputValue();
  await c.word.fill('');
  await c.page.reload();
  await expect(c.word).toHaveValue(first === 'zzkal' ? 'zzmwe' : 'zzkal');
});

test('when somebody else signs in, the page starts again for them, and what was being said waits for who said it', async ({context}) => {
  test.slow(); // the page starts three times
  const {page, ...ui} = await openWindow(context);
  const signIn = (user: string) => page.evaluate(([role, user]) => window.__PLAYWRIGHT_UTILS__.setProjectRole(role, user), [UserProjectRole.Editor, user] as const);
  const recorded = async () => (await find(page, ({lexemeForm}) => lexemeForm.seh === 'zzkali' && !!lexemeForm['seh-Zxxx-x-audio'])).length;
  await signIn('one');
  await ui.word.fill('zzkali');
  await ui.gloss.fill('fierce');
  await ui.gloss.press('Enter');
  await expect(ui.card).toHaveAttribute('data-status', 'saved');
  await ui.word.fill('zzhalf');
  await ui.record.click();
  await expect(ui.stop).toBeVisible();
  await page.waitForTimeout(1200); // what was said gets to the device each second

  await signIn('two');
  await expect(ui.record).toBeVisible();
  await expect(ui.word).toHaveValue('');
  await expect(ui.card).toBeHidden();
  await expect(ui.list).toHaveCount(0);
  await ui.word.fill('zzmwezi');
  await ui.gloss.fill('moon');
  await ui.gloss.press('Enter');
  await expect.poll(() => added(page)).toEqual([['zzkali', 'fierce'], ['zzmwezi', 'moon']]);
  expect(await recorded()).toBe(0);

  await signIn('one');
  await expect(ui.word).toHaveValue('zzhalf');
  await expect.poll(recorded).toBe(1);
});

test('a word survives when the app is killed at the Enter that adds it', async ({context}) => {
  const {page, ...ui} = await openWindow(context);
  await ui.word.fill('zzkali');
  await ui.gloss.fill('fierce');
  const reloaded = page.waitForEvent('load');
  await ui.gloss.evaluate((field) => {
    // A slow device: nothing gets into the database any more
    IDBDatabase.prototype.transaction = () => ({objectStore: () => ({put: () => ({}), delete: () => ({})})}) as never;
    field.dispatchEvent(new KeyboardEvent('keydown', {key: 'Enter', bubbles: true, cancelable: true}));
    location.reload();
  });
  await reloaded; // WebKit still answers from the old page for a while
  await page.waitForFunction(() => window.__PLAYWRIGHT_UTILS__?.demoApi);
  await expect.poll(async () => await ui.word.inputValue() === 'zzkali' || (await added(page)).length === 1).toBe(true);
});

test('a recording and a photo that are not saved yet survive a reload where the browser keeps no files', async ({context}) => {
  // As a private window of Safari, and WebKit in these tests
  await context.addInitScript(() => {
    const hasFile = (value: unknown): boolean => value instanceof Blob
      || !!value && typeof value === 'object' && !ArrayBuffer.isView(value) && Object.values(value).some(hasFile);
    const put = IDBObjectStore.prototype.put;
    IDBObjectStore.prototype.put = function (value, key) {
      if (hasFile(value)) throw new DOMException('Error preparing Blob/File data to be stored in object store', 'UnknownError');
      return put.call(this, value, key);
    };
  });
  const {page, ...ui} = await openWindow(context);
  await page.evaluate(() => { window.__PLAYWRIGHT_UTILS__.demoApi.saveFile = () => Promise.reject(new Error('refused')); });
  await page.getByTestId('photo-file').setInputFiles({name: 'goat.png', mimeType: 'image/png', buffer: Buffer.from('photo')});
  await expect(ui.card).toHaveAttribute('data-status', 'failed');
  await say(ui, page);
  await expect(ui.card).toHaveAttribute('data-status', 'failed', {timeout: 30_000});
  await page.reload();
  await page.waitForFunction(() => window.__PLAYWRIGHT_UTILS__?.demoApi);
  await expect.poll(async () => (await find(page, ({lexemeForm, senses}) =>
    !!lexemeForm['seh-Zxxx-x-audio'] && !!senses[0]?.pictures?.some(({mediaUri}) => mediaUri))).length, {timeout: 30_000}).toBe(1);
  const photo = page.getByTestId('added-words').locator('img');
  expect(await photo.evaluate(async (image: HTMLImageElement) => (await fetch(image.src)).text())).toBe('photo');
});
