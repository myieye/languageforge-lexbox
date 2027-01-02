import {expect, test, type CDPSession, type Locator, type Page} from '@playwright/test';
import type {IRichMultiString} from '$lib/dotnet-types';
import {DemoProjectPage} from './demo-project.page';

type Spans = {text: string; ws: string; bold?: string}[];

const styledNote: Spans = [
  {text: 'one', ws: 'en'},
  {text: 'two', ws: 'en', bold: 'On'},
];

/** Longer than the history waits before it starts a new undo step */
const newUndoStep = 600;

test.describe('Typing with an input method in a rich-text field', () => {
  test.skip(({browserName}) => browserName !== 'chromium', 'Only Chromium lets a test drive an input method');

  let projectPage: DemoProjectPage;
  let entryId: string;
  let cdp: CDPSession;

  test.beforeEach(async ({page}) => {
    projectPage = new DemoProjectPage(page);
    await projectPage.goto();
    entryId = await projectPage.api.getEntryIdAtIndex(1);
    cdp = await page.context().newCDPSession(page);
  });

  async function openNote(page: Page, spans: Spans): Promise<Locator> {
    await page.evaluate(
      async ({entryId, spans}) => {
        const api = window.__PLAYWRIGHT_UTILS__.demoApi;
        const before = (await api.getEntry(entryId))!;
        await api.updateEntry(before, {...before, note: (spans.length ? {en: {spans}} : {}) as IRichMultiString});
      },
      {entryId, spans},
    );
    await projectPage.entriesList.selectEntryByIndex(1);
    await projectPage.entryView.waitForEntryLoaded();
    const note = page.locator('[data-field-id="note"] [contenteditable="true"]').first();
    await expect(note).toHaveText(spans.map((span) => span.text).join(''));
    return note;
  }

  async function selectText(page: Page, note: Locator, start: number, count: number, click = true): Promise<void> {
    if (click) await note.click();
    await page.keyboard.press('Home');
    for (let i = 0; i < start; i++) await page.keyboard.press('ArrowRight');
    for (let i = 0; i < count; i++) await page.keyboard.press('Shift+ArrowRight');
    // The editor hears of a new selection a moment later, long before a person's next key
    await page.evaluate(() => new Promise((resolve) => requestAnimationFrame(() => setTimeout(resolve))));
  }

  async function compose(...steps: string[]): Promise<void> {
    for (const text of steps) {
      await cdp.send('Input.imeSetComposition', {text, selectionStart: text.length, selectionEnd: text.length});
    }
  }

  async function composeKaba(): Promise<void> {
    await compose('k', 'ka', 'kab', 'kaba');
    await cdp.send('Input.insertText', {text: 'kaba'});
  }

  async function expectSaved(page: Page, note: Locator, wsId: string, spans: Spans | undefined): Promise<void> {
    await note.blur();
    await expect
      .poll(() =>
        page.evaluate(
          async ({entryId, wsId}) => (await window.__PLAYWRIGHT_UTILS__.demoApi.getEntry(entryId))!.note[wsId]?.spans,
          {entryId, wsId},
        ),
      )
      .toEqual(spans);
  }

  test('never-filled field', async ({page}) => {
    const note = await openNote(page, []);
    await note.click();
    await compose('k', 'ka');
    await expect(note).toHaveText('ka');
    await compose('kab', 'kaba');
    await expect(note).toHaveText('kaba');
    await cdp.send('Input.insertText', {text: 'kaba'});
    await composeKaba();
    await page.keyboard.type('!');
    await expect(note).toHaveText('kabakaba!');
    await expectSaved(page, note, 'en', [{text: 'kabakaba!', ws: 'en'}]);
  });

  for (const [name, keys] of [
    ['emptied at once', ['ControlOrMeta+a', 'Backspace']],
    ['emptied letter by letter', ['End', ...Array<string>(6).fill('Backspace')]],
    ['selected text', ['ControlOrMeta+a']],
  ] as const) {
    test(name, async ({page}) => {
      const note = await openNote(page, styledNote);
      await note.click();
      for (const key of keys) await page.keyboard.press(key);
      await composeKaba();
      await expect(note).toHaveText('kaba');
      await expectSaved(page, note, 'en', [{text: 'kaba', ws: 'en'}]);
    });
  }

  for (const [name, keys, expected] of [
    ['start', ['Home'], ['kabaone', 'two']],
    ['end', ['End'], ['one', 'twokaba']],
    ['between spans', ['Home', 'ArrowRight', 'ArrowRight', 'ArrowRight'], ['onekaba', 'two']],
  ] as const) {
    test(`field with text keeps its styles, ${name}`, async ({page}) => {
      const note = await openNote(page, styledNote);
      await note.click();
      for (const key of keys) await page.keyboard.press(key);
      await composeKaba();
      await expectSaved(
        page,
        note,
        'en',
        styledNote.map((span, i) => ({...span, text: expected[i]})),
      );
    });
  }

  const threeSpans: Spans = [...styledNote, {text: 'end', ws: 'en'}];
  for (const [name, start, count, expected] of [
    ['parts of two spans', 1, 3, [{text: 'okaba', ws: 'en'}, {text: 'wo', ws: 'en', bold: 'On'}, threeSpans[2]]],
    ['one span and part of the next', 0, 4, [{text: 'kabawo', ws: 'en', bold: 'On'}, threeSpans[2]]],
    ['two whole spans', 0, 6, [{text: 'kabaend', ws: 'en'}]],
    ['the last two whole spans', 3, 6, [{text: 'onekaba', ws: 'en'}]],
    ['every span', 0, 9, [{text: 'kaba', ws: 'en'}]],
  ] as const) {
    test(`replacing a selection of ${name}`, async ({page}) => {
      const note = await openNote(page, threeSpans);
      await selectText(page, note, start, count);
      await composeKaba();
      await page.keyboard.type('!');
      await page.keyboard.press('Backspace');
      await expectSaved(page, note, 'en', [...expected]);
    });

    test(`undoing a replaced selection of ${name}`, async ({page}) => {
      const note = await openNote(page, threeSpans);
      await selectText(page, note, start, count);
      await composeKaba();
      const replaced = expected.map((span) => span.text).join('');
      await expect(note).toHaveText(replaced);
      await page.keyboard.press('ControlOrMeta+z');
      await expect(note).toHaveText('onetwoend');
      await page.keyboard.press('ControlOrMeta+y');
      await expect(note).toHaveText(replaced);
      await page.keyboard.press('ControlOrMeta+z');
      await expectSaved(page, note, 'en', threeSpans);
    });
  }

  test('undoing a replaced selection keeps a letter typed elsewhere just before', async ({page}) => {
    const note = await openNote(page, threeSpans);
    await note.click();
    await page.keyboard.press('End');
    await page.keyboard.type('x');
    await selectText(page, note, 0, 4, false);
    await composeKaba();
    await expect(note).toHaveText('kabawoendx');
    await page.keyboard.press('ControlOrMeta+z');
    await expect(note).toHaveText('onetwoendx');
  });

  test('caret behind the final <br>', async ({page}) => {
    const note = await openNote(page, styledNote);
    await note.click();
    await expect
      .poll(() =>
        note.evaluate((el) => {
          const span = el.lastElementChild!;
          const selection = getSelection()!;
          const isThere = selection.anchorNode === span && selection.anchorOffset === span.childNodes.length;
          if (!isThere) selection.collapse(span, span.childNodes.length);
          return isThere;
        }),
      )
      .toBe(true);
    await composeKaba();
    await expectSaved(page, note, 'en', [styledNote[0], {...styledNote[1], text: 'twokaba'}]);
  });

  test('several writing systems keep their own text', async ({page}) => {
    await openNote(page, []);
    const notes = page.locator('[data-field-id="note"] [contenteditable="true"]');
    expect(await notes.count()).toBeGreaterThan(1);
    for (const note of [notes.nth(0), notes.nth(1)]) {
      await note.click();
      await composeKaba();
      await expect(note).toHaveText('kaba');
    }
    const saved = () =>
      page.evaluate(async (id) => (await window.__PLAYWRIGHT_UTILS__.demoApi.getEntry(id))!.note, entryId);
    await notes.nth(1).blur();
    await expect.poll(async () => Object.keys(await saved())).toHaveLength(2);
    for (const [ws, value] of Object.entries(await saved())) expect(value.spans).toEqual([{text: 'kaba', ws}]);
  });

  test('cancelling leaves the field empty and usable', async ({page}) => {
    const note = await openNote(page, []);
    const emptyHeight = (await note.boundingBox())!.height;
    await note.click();
    await compose('k', 'ka', '');
    await expect(note).toHaveText('');
    expect((await note.boundingBox())!.height).toBe(emptyHeight);
    await page.keyboard.press('Backspace');
    await composeKaba();
    await expect(note).toHaveText('kaba');
    await expectSaved(page, note, 'en', [{text: 'kaba', ws: 'en'}]);
  });

  test('undo and redo', async ({page}) => {
    const note = await openNote(page, styledNote);
    await note.click();
    await page.keyboard.press('ControlOrMeta+a');
    await composeKaba();
    await expect(note).toHaveText('kaba');
    await page.keyboard.press('ControlOrMeta+z');
    await expect(note).toHaveText('onetwo');
    await page.keyboard.press('ControlOrMeta+y');
    await expect(note).toHaveText('kaba');
    await page.keyboard.press('ControlOrMeta+z');
    await expectSaved(page, note, 'en', styledNote);
  });

  for (const how of ['typing', 'composing']) {
    test(`deleting a styled text while composing, then ${how}, can be undone`, async ({page}) => {
      const spans = [{text: 'ab', ws: 'de', bold: 'On'}];
      const note = await openNote(page, spans);
      await selectText(page, note, 2, 0);
      // a phone's keyboard composes the word before the caret again
      await cdp.send('Input.imeSetComposition', {
        text: 'a',
        selectionStart: 1,
        selectionEnd: 1,
        replacementStart: 0,
        replacementEnd: 2,
      });
      await page.evaluate(() => document.execCommand('delete'));
      await expect(note).toHaveText('');
      await compose('');
      await page.waitForTimeout(newUndoStep);

      if (how === 'typing') await page.keyboard.type('kaba');
      else await composeKaba();
      await expect(note).toHaveText('kaba');
      await page.waitForTimeout(newUndoStep);

      for (let i = 0; i < 5; i++) await page.keyboard.press('ControlOrMeta+z');
      await expect(note).toHaveText('ab');
      await expect(note.locator('.customized')).toHaveText('ab');
      for (let i = 0; i < 5; i++) await page.keyboard.press('ControlOrMeta+y');
      await expect(note).toHaveText('kaba');
      await expectSaved(page, note, 'en', [{text: 'kaba', ws: 'en'}]);
    });
  }

  test('undo in a never-filled field', async ({page}) => {
    const note = await openNote(page, []);
    await note.click();
    await composeKaba();
    await expect(note).toHaveText('kaba');
    await page.keyboard.press('ControlOrMeta+z');
    await expect(note).toHaveText('');
    await page.keyboard.press('ControlOrMeta+y');
    await expect(note).toHaveText('kaba');
  });

  test('a line break after composed text shows', async ({page}) => {
    const note = await openNote(page, []);
    const oneLine = (await note.boundingBox())!.height;
    await note.click();
    await composeKaba();
    await page.keyboard.press('Shift+Enter');
    await expect.poll(async () => (await note.boundingBox())!.height).toBeGreaterThan(oneLine);
    await page.keyboard.type('x');
    await expectSaved(page, note, 'en', [{text: 'kaba\u2028x', ws: 'en'}]);
  });

  test('text composed on a new line is not duplicated', async ({page}) => {
    const note = await openNote(page, []);
    await note.click();
    await page.keyboard.type('ab');
    await page.keyboard.press('Shift+Enter');
    await composeKaba();
    await expectSaved(page, note, 'en', [{text: 'ab\u2028kaba', ws: 'en'}]);
  });

  test('two line breaks stay in one span', async ({page}) => {
    const note = await openNote(page, []);
    await note.click();
    await page.keyboard.type('ab');
    await page.keyboard.press('Shift+Enter');
    await page.keyboard.press('Shift+Enter');
    await page.keyboard.type('x');
    await expectSaved(page, note, 'en', [{text: 'ab\u2028\u2028x', ws: 'en'}]);
  });

  test('backspace removes a line break at the end', async ({page}) => {
    const note = await openNote(page, []);
    await note.click();
    await page.keyboard.type('ab');
    await page.keyboard.press('Shift+Enter');
    await page.keyboard.press('Backspace');
    await page.keyboard.type('x');
    await expectSaved(page, note, 'en', [{text: 'abx', ws: 'en'}]);
  });

  test('a line break can be undone', async ({page}) => {
    const note = await openNote(page, []);
    await note.click();
    await page.keyboard.type('ab');
    await page.waitForTimeout(600); // longer than the undo history's grouping of quick edits
    await page.keyboard.press('Shift+Enter');
    await page.keyboard.press('ControlOrMeta+z');
    await page.keyboard.type('x');
    await expectSaved(page, note, 'en', [{text: 'abx', ws: 'en'}]);
  });

  test('a composition that never gets any text saves nothing', async ({page}) => {
    const note = await openNote(page, []);
    const updates = () => page.evaluate(() => (window as unknown as {updates: number}).updates);
    await page.evaluate(() => {
      const api = window.__PLAYWRIGHT_UTILS__.demoApi;
      const updateEntry = api.updateEntry.bind(api);
      const counter = Object.assign(window, {updates: 0});
      api.updateEntry = (...args) => {
        counter.updates++;
        return updateEntry(...args);
      };
    });
    await note.click();
    for (const type of ['compositionstart', 'compositionend']) await note.dispatchEvent(type);
    await note.blur();
    await page.waitForTimeout(500);
    expect(await updates()).toBe(0);
    // the counter does see a save
    await note.click();
    await composeKaba();
    await expectSaved(page, note, 'en', [{text: 'kaba', ws: 'en'}]);
    expect(await updates()).toBe(1);
  });

  test('ordinary typing in a never-filled field can be undone, erased and composed over', async ({page}) => {
    const note = await openNote(page, []);
    await note.click();
    await page.keyboard.type('abc');
    await page.keyboard.press('ControlOrMeta+z');
    await expect(note).toHaveText('');
    await page.keyboard.press('ControlOrMeta+y');
    await expect(note).toHaveText('abc');
    for (let i = 0; i < 3; i++) await page.keyboard.press('Backspace');
    await expect(note).toHaveText('');
    await composeKaba();
    await expect(note).toHaveText('kaba');
    await expectSaved(page, note, 'en', [{text: 'kaba', ws: 'en'}]);
  });

  test('a save during the composition does not interrupt it', async ({page}) => {
    await page.clock.install();
    const note = await openNote(page, []);
    await note.click();
    await compose('k', 'ka');
    await page.clock.fastForward('06:00');
    await expect
      .poll(() =>
        page.evaluate(
          async (id) => (await window.__PLAYWRIGHT_UTILS__.demoApi.getEntry(id))!.note.en?.spans,
          entryId,
        ),
      )
      .toEqual([{text: 'ka', ws: 'en'}]);
    await compose('kab', 'kaba');
    await cdp.send('Input.insertText', {text: 'kaba'});
    await page.clock.runFor(1000);
    await expect(note).toHaveText('kaba');
    await expectSaved(page, note, 'en', [{text: 'kaba', ws: 'en'}]);
  });

  test.describe('with a virtual keyboard', () => {
    test.use({hasTouch: true, isMobile: true, viewport: {width: 390, height: 800}});

    test('focus puts the caret after the last span', async ({page}) => {
      await page.evaluate(() => window.__PLAYWRIGHT_UTILS__.setHasHardwareKeyboard(false));
      const note = await openNote(page, styledNote);
      await note.focus();
      await composeKaba();
      await expect(note).toHaveText('onetwokaba');
      await expectSaved(page, note, 'en', [styledNote[0], {...styledNote[1], text: 'twokaba'}]);
    });
  });
});
