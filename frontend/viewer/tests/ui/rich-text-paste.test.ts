import {expect, test, type Locator, type Page} from '@playwright/test';
import {DemoProjectPage} from './demo-project.page';

// FieldWorks marks a line break inside a field with this character
const lineBreak = '\u2028';

const word = {
  'text/plain': 'one two\r\nthree\r\n',
  'text/html': `<html xmlns:o="urn:schemas-microsoft-com:office:office"><head><style><!-- p.MsoNormal {margin:0} --></style></head>
<body lang=EN-US><!--StartFragment--><p class=MsoNormal>one
two<o:p></o:p></p><p class=MsoNormal><b>thr</b>ee<o:p></o:p></p><!--EndFragment--></body></html>`,
  'text/rtf': String.raw`{\rtf1 one two\par three\par}`,
};
const spreadsheet = {
  'text/plain': 'one\ttwo\r\nthree\tfour\r\n',
  'text/html': '<table><tr><td>one</td><td>two</td></tr>\n<tr><td>three</td><td>four</td></tr></table>',
};

test.describe('Pasting into a rich-text field', () => {
  let projectPage: DemoProjectPage;
  let entryId: string;

  test.beforeEach(async ({page}) => {
    projectPage = new DemoProjectPage(page);
    await projectPage.goto();
    entryId = await projectPage.api.getEntryIdAtIndex(1);
  });

  async function openNote(page: Page, text: string): Promise<Locator> {
    await page.evaluate(
      async ({entryId, text}) => {
        const api = window.__PLAYWRIGHT_UTILS__.demoApi;
        const before = (await api.getEntry(entryId))!;
        await api.updateEntry(before, {...before, note: text ? {en: {spans: [{text, ws: 'en'}]}} : {}});
      },
      {entryId, text},
    );
    await projectPage.entriesList.selectEntryByIndex(1);
    await projectPage.entryView.waitForEntryLoaded();
    const note = page.locator('[data-field-id="note"] [contenteditable="true"]').first();
    await expect(note).toHaveText(text);
    await note.click();
    return note;
  }

  async function paste(field: Locator, data: Record<string, string>): Promise<void> {
    await field.evaluate(async (element, data) => {
      // the editor hears about a moved caret a little later than the browser moves it
      await new Promise((resolve) => setTimeout(resolve, 100));
      const clipboardData = new DataTransfer();
      for (const [type, value] of Object.entries(data)) clipboardData.setData(type, value);
      element.dispatchEvent(new ClipboardEvent('paste', {clipboardData, bubbles: true, cancelable: true}));
    }, data);
  }

  function savedSpans(page: Page): Promise<unknown> {
    return page.evaluate(
      async (entryId) => (await window.__PLAYWRIGHT_UTILS__.demoApi.getEntry(entryId))!.note.en?.spans,
      entryId,
    );
  }

  async function expectSaved(page: Page, note: Locator, text: string): Promise<void> {
    await note.blur();
    await expect
      .poll(() => savedSpans(page))
      .toEqual([{text, ws: 'en'}]);
  }

  for (const [source, data, expected] of [
    ['plain text', {'text/plain': 'one two\nthree'}, `one two${lineBreak}three`],
    ['plain text with Windows line ends', {'text/plain': 'one two\r\nthree\r\n'}, `one two${lineBreak}three`],
    ['plain text with a FieldWorks line break', {'text/plain': `one two${lineBreak}three`}, `one two${lineBreak}three`],
    ['Word', word, `one two${lineBreak}three`],
    ['Word with a manual line break', {'text/plain': 'one two\vthree'}, `one two${lineBreak}three`],
    [
      'a web page',
      {'text/plain': 'one two\n\nthree', 'text/html': '<meta charset="utf-8"><p>one\n  two</p><p>three</p>'},
      `one two${lineBreak}${lineBreak}three`,
    ],
    ['a spreadsheet', spreadsheet, `one two${lineBreak}three four`],
    [
      'a spreadsheet cell with a break and quotes',
      {
        'text/plain': '"one ""two""\nthree"\tfour\r\n"five"\r\n',
        'text/html': 
          '<html xmlns:x="urn:schemas-microsoft-com:office:excel"><table><tr><td>one "two"<br>three</td><td>four</td></tr><tr><td>"five"</td></tr></table></html>',
      },
      `one "two"${lineBreak}three four${lineBreak}"five"`,
    ],
    [
      'a quotation in a web table',
      {'text/plain': '"one\ntwo"', 'text/html': '<table><tr><td>"one<br>two"</td></tr></table>'},
      `"one${lineBreak}two"`,
    ],
    [
      'a quotation in a web table that mentions a spreadsheet program',
      {
        'text/plain': '"LibreOffice\ntwo"',
        'text/html': '<table><tr><td>"<a href="/wiki/LibreOffice">LibreOffice</a><br>two"</td></tr></table>',
      },
      `"LibreOffice${lineBreak}two"`,
    ],
    [
      'a LibreOffice cell with a break',
      {
        'text/plain': '"one\ntwo"\n',
        'text/html':
          '<html><head><meta name="generator" content="LibreOffice 24.8.2 (Linux)"/></head><body><table><tr><td>one<br>two</td></tr></table></body></html>',
      },
      `one${lineBreak}two`,
    ],
    ['quoted plain text', {'text/plain': '"one\ntwo"'}, `"one${lineBreak}two"`],
    ['Word with a page break', {'text/plain': 'one two\fthree\r\n'}, `one two${lineBreak}three`],
    [
      'text with control characters that FieldWorks cannot save',
      {'text/plain': 'one\u0000 \u0007two\nth\u001free\ufffe'},
      `one two${lineBreak}three`,
    ],
    ['one cell', {'text/plain': 'one\r\n', 'text/html': '<table><tr><td>one</td></tr></table>'}, 'one'],
    ['one line', {'text/plain': ' one ', 'text/html': '<b> one </b>'}, ' one '],
  ] as [string, Record<string, string>, string][]) {
    test(`keeps the lines of ${source}`, async ({page}) => {
      const note = await openNote(page, '');
      await paste(note, data);
      await expectSaved(page, note, expected);
    });
  }

  test('puts lines at the caret, and undoes them in one step', async ({page}) => {
    const note = await openNote(page, 'startend');
    await page.keyboard.press('Home');
    for (let i = 0; i < 5; i++) await page.keyboard.press('ArrowRight');
    await paste(note, word);
    await page.keyboard.press('ControlOrMeta+z');
    await expect(note).toHaveText('startend');
    await page.keyboard.press('ControlOrMeta+y');
    await page.keyboard.type('!');
    await expectSaved(page, note, `startone two${lineBreak}three!end`);
  });

  test('keeps a FieldWorks line break at the end of the pasted text', async ({page}) => {
    const note = await openNote(page, 'end');
    await page.keyboard.press('Home');
    await paste(note, {'text/plain': `one${lineBreak}${lineBreak}`});
    await expectSaved(page, note, `one${lineBreak}${lineBreak}end`);
  });

  test('replaces a selected text', async ({page}) => {
    const note = await openNote(page, 'old text');
    await page.keyboard.press('ControlOrMeta+a');
    await paste(note, word);
    await expectSaved(page, note, `one two${lineBreak}three`);
  });

  test('keeps the styles of the text around it', async ({page}) => {
    const note = await openNote(page, 'x');
    await page.evaluate(async (entryId) => {
      const api = window.__PLAYWRIGHT_UTILS__.demoApi;
      const before = (await api.getEntry(entryId))!;
      const spans = [{text: 'bold', ws: 'en', bold: 'On'}, {text: 'plain', ws: 'en'}];
      await api.updateEntry(before, {...before, note: {en: {spans}}} as unknown as typeof before);
    }, entryId);
    await expect(note).toHaveText('boldplain');
    await note.click();
    await page.keyboard.press('Home');
    await page.keyboard.press('ArrowRight');
    await paste(note, word);
    await note.blur();
    await expect
      .poll(() => savedSpans(page))
      .toEqual([
        {text: `bone two${lineBreak}threeold`, ws: 'en', bold: 'On'},
        {text: 'plain', ws: 'en'},
      ]);
  });

  test('a picture does not replace the selected text', async ({page}) => {
    const note = await openNote(page, 'kept');
    await page.keyboard.press('ControlOrMeta+a');
    await paste(note, {'text/html': '<img src="data:,">'});
    await page.keyboard.press('ArrowRight');
    await page.keyboard.type('!');
    await expectSaved(page, note, 'kept!');
  });

  for (const [field, before] of [
    ['with text', 'start'],
    ['without text', ''],
  ]) {
    test(`keeps the lines of text dropped in a field ${field}`, async ({page}) => {
      const note = await openNote(page, before);
      await note.evaluate((element, data) => {
        const dataTransfer = new DataTransfer();
        for (const [type, value] of Object.entries(data)) dataTransfer.setData(type, value);
        const {right, top, height} = element.getBoundingClientRect();
        const position = {clientX: right - 20, clientY: top + height / 2};
        element.dispatchEvent(new DragEvent('drop', {dataTransfer, bubbles: true, cancelable: true, ...position}));
      }, word);
      await expectSaved(page, note, `${before}one two${lineBreak}three`);
    });
  }

  test('copies its own line break at the end', async ({page, browserName}) => {
    test.skip(browserName !== 'chromium', 'Only Chromium gives a headless test a real clipboard');
    const note = await openNote(page, `one${lineBreak}two`);
    await page.keyboard.press('ControlOrMeta+Home');
    for (let i = 0; i < 4; i++) await page.keyboard.press('Shift+ArrowRight');
    await page.keyboard.press('ControlOrMeta+c');
    await page.keyboard.press('ArrowLeft');
    await page.keyboard.press('ControlOrMeta+v');
    await expectSaved(page, note, `one${lineBreak}one${lineBreak}two`);
  });

  test('copies its own lines to another field, and to one line in a plain field', async ({page, browserName}) => {
    test.skip(browserName !== 'chromium', 'Only Chromium gives a headless test a real clipboard');
    const note = await openNote(page, `one two${lineBreak}${lineBreak}three`);
    await page.keyboard.press('ControlOrMeta+a');
    await page.keyboard.press('ControlOrMeta+c');
    await page.keyboard.press('ArrowRight');
    await page.keyboard.press('ControlOrMeta+v');
    await expectSaved(page, note, `one two${lineBreak}${lineBreak}threeone two${lineBreak}${lineBreak}three`);

    const lexeme = page.locator('[data-field-id="lexemeForm"]:visible input').first();
    await lexeme.click();
    await page.keyboard.press('ControlOrMeta+a');
    await page.keyboard.press('ControlOrMeta+v');
    await expect(lexeme).toHaveValue('one two  three');
  });
});
