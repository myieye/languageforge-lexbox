import {expect, test, type Locator, type Page} from '@playwright/test';
import {DemoProjectPage} from './demo-project.page';

// Installed on the test machines (Playwright's browser dependencies bring it), and visibly not Noto Sans.
const installed = 'Liberation Serif';
const missing = 'No Such Font SIL';

/** The demo's writing systems all have the font "???". */
async function setFonts(page: Page, fonts: Record<string, string>) {
  await page.route(/demo-entry-data\.ts/, async (route) => {
    const response = await route.fetch();
    const body = (await response.text()).replace(
      /(["']?wsId["']?: ["']([^"']+)["'][^}]*?["']?font["']?: )["']\?\?\?["']/g,
      (match, start: string, wsId: string) => fonts[wsId] === undefined ? match : start + JSON.stringify(fonts[wsId]),
    );
    await route.fulfill({response, body});
  });
}

async function openProject(page: Page, fonts: Record<string, string>): Promise<DemoProjectPage> {
  await setFonts(page, fonts);
  const projectPage = new DemoProjectPage(page);
  await projectPage.goto();
  await projectPage.entriesList.waitForSkeletonsToResolve();
  return projectPage;
}

/** The fonts the browser really drew the element's text with, not the ones the CSS asks for. */
async function drawnFonts(locator: Locator): Promise<string[]> {
  const page = locator.page();
  const cdp = await page.context().newCDPSession(page);
  await cdp.send('DOM.enable');
  await cdp.send('CSS.enable');
  await cdp.send('DOM.getDocument');
  // Through a global rather than a marker attribute, which the rich text editor would notice
  await locator.evaluate(el => Object.assign(window, {fontProbe: el}));
  const {result} = await cdp.send('Runtime.evaluate', {expression: 'fontProbe'});
  const {nodeId} = await cdp.send('DOM.requestNode', {objectId: result.objectId!});
  const {fonts} = await cdp.send('CSS.getPlatformFontsForNode', {nodeId});
  await cdp.detach();
  return fonts.map(f => f.familyName);
}

test.describe('Writing system fonts', () => {
  test.skip(({browserName}) => browserName !== 'chromium', 'Asks Chromium which fonts it drew');

  test('text is drawn in the font of its writing system, everything else as before', async ({page}) => {
    const projectPage = await openProject(page, {seh: installed, en: missing});
    const row = projectPage.entriesList.entryRows.first();
    const headword = row.locator('h2 [data-ws="seh"]');
    await expect(headword).toHaveText(/\S/);
    expect(await drawnFonts(headword)).toEqual([installed]);
    await expect(row.locator('div[data-ws]')).toHaveAttribute('data-ws', 'en');

    await projectPage.entriesList.selectEntryByIndex(0);
    await projectPage.entryView.waitForEntryLoaded();
    const lexeme = page.locator('[data-field-id="lexemeForm"]');
    await expect(lexeme.locator('input[data-ws="seh"]')).toHaveCSS('font-family', new RegExp(`^"${installed}"`));
    // Another writing system in the same field, and the label of this one
    await expect(lexeme.locator('input[data-ws="ny"]')).toHaveCSS('font-family', /^"Noto Sans"/);
    expect(await drawnFonts(lexeme.locator('label').first())).toEqual(['Noto Sans']);

    // The dictionary preview and the title
    expect(await drawnFonts(page.locator('strong [data-ws="seh"]').first())).toEqual([installed]);
    expect(await drawnFonts(page.locator('h2[data-ws="seh"]'))).toEqual([installed]);
    // A font this device lacks
    const gloss = page.locator('span[data-ws="en"]').first();
    await expect(gloss).toHaveCSS('font-family', new RegExp(`^"${missing}"`));
    expect(await drawnFonts(gloss)).toEqual(['Noto Sans']);
    // Text that names no writing system gets the project's fonts only for letters Noto Sans lacks
    await expect(page.locator('body')).toHaveCSS('font-family', `"Noto Sans", "System Emoji", "${installed}", "${missing}", sans-serif`);
  });

  test('a font FieldWorks sets by itself only draws letters the app font lacks', async ({page}) => {
    // Test machines draw Times New Roman with the metric-compatible Liberation Serif
    const projectPage = await openProject(page, {seh: 'Times New Roman'});
    const id = await projectPage.api.getEntryIdAtIndex(0);
    await page.evaluate(async (entryId) => {
      const api = window.__PLAYWRIGHT_UTILS__.demoApi;
      const before = (await api.getEntry(entryId))!;
      await api.updateEntry(before, {...before, note: {en: {spans: [{text: '\u05d0\u05d1', ws: 'seh'}]}}});
    }, id);
    await projectPage.entriesList.selectEntryByIndex(0);
    await projectPage.entryView.waitForEntryLoaded();
    expect(await drawnFonts(page.locator('h2[data-ws="seh"]'))).toEqual(['Noto Sans']);
    const hebrew = page.locator('[data-field-id="note"] [contenteditable] span', {hasText: '\u05d0'});
    expect(await drawnFonts(hebrew)).toEqual([installed]);
  });

  test('closing the project removes its fonts', async ({page}) => {
    await openProject(page, {seh: installed});
    const style = page.locator('style[data-writing-system-fonts]');
    await expect(style).toHaveCount(1);
    await page.getByText('Close Dictionary').click();
    await expect(page.getByText('Close Dictionary')).toHaveCount(0);
    await expect(style).toHaveCount(0);
  });

  test('a run of rich text keeps the font of its own writing system', async ({page}) => {
    const projectPage = await openProject(page, {seh: installed, pt: installed});
    const id = await projectPage.api.getEntryIdAtIndex(0);
    await page.evaluate(async (entryId) => {
      const api = window.__PLAYWRIGHT_UTILS__.demoApi;
      const before = (await api.getEntry(entryId))!;
      await api.updateEntry(before, {...before, note: {
        en: {spans: [{text: 'see ', ws: 'en'}, {text: 'nyumba', ws: 'seh'}, {text: ' there', ws: 'en'}]},
        pt: {spans: [{text: 'veja ', ws: 'pt'}, {text: 'house', ws: 'en'}]},
      }});
    }, id);
    await projectPage.entriesList.selectEntryByIndex(0);
    await projectPage.entryView.waitForEntryLoaded();
    const note = page.locator('[data-field-id="note"] [data-ws="en"] [contenteditable]').first();
    await expect(note).toContainText('see nyumba there');
    expect(await drawnFonts(note.locator('span', {hasText: 'nyumba'}))).toEqual([installed]);
    expect(await drawnFonts(note.locator('span', {hasText: 'see'}))).toEqual(['Noto Sans']);
    // A run whose writing system has no font doesn't take the field's
    const ptNote = page.locator('[data-field-id="note"] [data-ws="pt"] [contenteditable]').first();
    expect(await drawnFonts(ptNote.locator('span', {hasText: 'veja'}))).toEqual([installed]);
    expect(await drawnFonts(ptNote.locator('span', {hasText: 'house'}))).toEqual(['Noto Sans']);

    // Editing leaves the runs alone
    await note.click();
    await page.keyboard.press('End');
    await page.keyboard.type('X');
    await page.locator('h2').first().click();
    await expect.poll(async () => page.evaluate(async (entryId) =>
      (await window.__PLAYWRIGHT_UTILS__.demoApi.getEntry(entryId))!.note.en.spans, id),
    ).toEqual([{text: 'see ', ws: 'en'}, {text: 'nyumba', ws: 'seh'}, {text: ' thereX', ws: 'en'}]);
  });

  test('fonts this device lacks, and placeholders, change nothing', async ({page, browser}) => {
    const placeholders = await openProject(page, {seh: '<default font>', en: '???'});
    await expect(page.locator('style[data-writing-system-fonts]')).toHaveCount(0);
    await placeholders.entriesList.selectEntryByIndex(0);
    await placeholders.entryView.waitForEntryLoaded();

    const other = await browser.newPage();
    const withMissing = await openProject(other, {seh: missing, en: missing, pt: missing});
    await expect(other.locator('style[data-writing-system-fonts]')).toHaveCount(1);
    await withMissing.entriesList.selectEntryByIndex(0);
    await withMissing.entryView.waitForEntryLoaded();

    function boxes(p: Page) {
      return p.locator('[data-ws]').evaluateAll(els => els.map(el => {
        const {x, y, width, height} = el.getBoundingClientRect();
        return [el.getAttribute('data-ws'), x, y, width, height].join(' ');
      }));
    }
    const expected = await boxes(page);
    expect(expected.length).toBeGreaterThan(10);
    await expect.poll(() => boxes(other)).toEqual(expected);
    await other.close();
  });

  for (const viewport of [{width: 1280, height: 800}, {width: 390, height: 800}]) {
    test(`rows keep their height at ${viewport.width}px`, async ({page, browser}) => {
      await page.setViewportSize(viewport);
      const plain = await openProject(page, {});
      const other = await browser.newPage({viewport});
      const changed = await openProject(other, {seh: installed, en: installed});
      const difference = await changed.entriesList.measureItemHeight() - await plain.entriesList.measureItemHeight();
      expect(Math.abs(difference)).toBeLessThanOrEqual(2);
      await other.close();
    });
  }
});
