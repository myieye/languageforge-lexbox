import {expect, test, type Locator, type Page} from '@playwright/test';
import {DemoProjectPage} from './demo-project.page';

const word = 'كتاب';

/** Gives two of the demo's writing systems right-to-left codes: Arabic (vernacular) and Urdu (analysis) */
async function openProject(page: Page, codes: Record<string, string> = {ny: 'ar', fr: 'ur'}): Promise<DemoProjectPage> {
  await page.route(/demo-entry-data\.ts/, async (route) => {
    const response = await route.fetch();
    const body = (await response.text()).replace(
      new RegExp(`(["']?wsId["']?: )["'](${Object.keys(codes).join('|')})["']`, 'g'),
      (_match, start: string, wsId: string) => `${start}"${codes[wsId]}"`,
    );
    await route.fulfill({response, body});
  });
  const projectPage = new DemoProjectPage(page);
  await projectPage.goto();
  await projectPage.entriesList.waitForSkeletonsToResolve();
  return projectPage;
}

async function addEntry(page: Page, texts: {form?: string; formWs?: string; gloss?: string; definition?: string}): Promise<string> {
  return page.evaluate(async ({form, formWs = 'seh', gloss, definition}) => {
    const {demoApi} = window.__PLAYWRIGHT_UTILS__;
    const [first] = await demoApi.getEntries({offset: 0, count: 1} as never);
    const id = crypto.randomUUID();
    await demoApi.createEntry({
      ...first,
      id,
      lexemeForm: form ? {[formWs]: form} : {},
      citationForm: {},
      components: [],
      complexForms: [],
      senses: [{
        ...first.senses[0], id: crypto.randomUUID(), entryId: id, exampleSentences: [], semanticDomains: [], pictures: [],
        gloss: gloss ? {ur: gloss} : {},
        definition: definition ? {en: {spans: [{text: definition, ws: 'en'}]}} : {},
      }],
    }, {includeComplexFormsAndComponents: true, autoAddMainPublication: false});
    return id;
  }, texts);
}

const direction = (locator: Locator) => locator.evaluate((el) => getComputedStyle(el).direction);

/** Where a character is drawn, for text in an element (not an input) */
function charLeft(locator: Locator, char: string): Promise<number> {
  return locator.evaluate((el, c) => {
    const walker = document.createTreeWalker(el, NodeFilter.SHOW_TEXT);
    while (walker.nextNode()) {
      const index = walker.currentNode.textContent!.indexOf(c);
      if (index < 0) continue;
      const range = document.createRange();
      range.setStart(walker.currentNode, index);
      range.setEnd(walker.currentNode, index + 1);
      return range.getBoundingClientRect().left;
    }
    throw new Error(`${c} not found`);
  }, char);
}

const box = (page: Page, field: string, wsId: string) =>
  page.locator(`[data-field-id="${field}"]`).first().locator(`[title$="(${wsId})"]`).first().locator('input, [contenteditable]').first();

test.describe('Right-to-left text', () => {
  test('fields have the direction of their writing system, whatever the text', async ({page}) => {
    const projectPage = await openProject(page);
    await projectPage.entriesList.selectEntryByIndex(0);
    await projectPage.entryView.waitForEntryLoaded();

    const arabic = box(page, 'lexemeForm', 'ar');
    for (const text of ['', `1. ${word}`, `(${word})`, `abc ${word}`]) {
      await arabic.fill(text);
      expect(await direction(arabic), text).toBe('rtl');
    }
    // Sena: Latin letters by default, but the code doesn't say so
    const sena = box(page, 'lexemeForm', 'seh');
    await sena.fill('nyumba.');
    expect(await direction(sena)).toBe('ltr');
    await sena.fill(`(${word}.`);
    expect(await direction(sena)).toBe('rtl');

    expect(await direction(box(page, 'definition', 'ur'))).toBe('rtl');
    const english = box(page, 'definition', 'en');
    await english.fill(`${word} is a book.`);
    expect(await direction(english)).toBe('ltr');
    // The app itself stays as it is
    expect(await direction(page.locator('[data-field-id="lexemeForm"] label').first())).toBe('ltr');
  });

  test('a right-to-left text stops before the audio button of its field', async ({page}) => {
    await page.route(/demo-entry-data\.ts/, async (route) => {
      const response = await route.fetch();
      const body = (await response.text()).replace(/(["']?wsId["']?: )["']seh["']/g, '$1"seh-Arab"');
      await route.fulfill({response, body});
    });
    const projectPage = new DemoProjectPage(page);
    await projectPage.goto();
    await projectPage.entriesList.selectEntryByIndex(0);
    await projectPage.entryView.waitForEntryLoaded();
    const input = page.locator('[data-field-id="lexemeForm"]').getByRole('textbox').first();
    await input.fill(`${word} ${word}`);
    expect(await direction(input)).toBe('rtl');
    const button = page.locator('[data-field-id="lexemeForm"] [data-audio-buttons] button').first();
    await expect(button).toBeVisible();
    const textEnd = await input.evaluate((el) => el.getBoundingClientRect().right - parseFloat(getComputedStyle(el).paddingRight));
    expect(textEnd).toBeLessThanOrEqual((await button.boundingBox())!.x);
  });

  test('the reference of an example has the direction of its writing system, whatever the text', async ({page}) => {
    await openProject(page, {en: 'ur'});
    await page.locator('button:has(.i-mdi-layers)').first().click();
    await page.getByRole('radio', {name: 'FieldWorks Classic'}).click();
    await page.keyboard.press('Escape');
    const id = await page.evaluate(async () => {
      const entries = await window.__PLAYWRIGHT_UTILS__.demoApi.getEntries({offset: 0, count: 1000} as never);
      return entries.find(e => e.senses.some(s => s.exampleSentences.length))!.id;
    });
    await page.evaluate((id) => {
      history.pushState({}, '', `/testing/project-view/browse?entryId=${id}&entryOpen=true`);
      window.dispatchEvent(new PopStateEvent('popstate'));
    }, id);

    const reference = page.locator('[data-field-id="reference"] [contenteditable]').first();
    for (const text of ['(Gen 1)', `${word}.`]) {
      await reference.fill(text);
      expect(await direction(reference), text).toBe('rtl');
    }
  });

  test('rich text: the caret, Home and End follow the direction, and only the text is stored', async ({page}) => {
    const projectPage = await openProject(page);
    const id = await projectPage.api.getEntryIdAtIndex(0);
    await projectPage.entriesList.selectEntryByIndex(0);
    await projectPage.entryView.waitForEntryLoaded();

    const urdu = box(page, 'definition', 'ur');
    await urdu.click();
    await page.keyboard.type('بت.');
    // The full stop ends the text, so it is drawn at the left
    expect(await charLeft(urdu, '.')).toBeLessThan(await charLeft(urdu, 'ب'));
    await page.keyboard.press('ArrowRight');
    await page.keyboard.type('ج');
    await expect(urdu).toHaveText('بتج.');
    await page.keyboard.press('Home');
    await page.keyboard.type('(');
    await page.keyboard.press('End');
    await page.keyboard.type(')');
    await expect(urdu).toHaveText('(بتج.)');
    await page.keyboard.press('Home');
    await page.keyboard.press('ArrowLeft');
    await page.keyboard.type('د');
    await expect(urdu).toHaveText('(دبتج.)');
    await page.keyboard.press('Tab');
    await expect(urdu).not.toBeFocused();

    await expect.poll(() => page.evaluate(async (entryId) => {
      const entry = await window.__PLAYWRIGHT_UTILS__.demoApi.getEntry(entryId);
      return entry!.senses[0].definition.ur;
    }, id)).toEqual({spans: [{text: '(دبتج.)', ws: 'ur'}]});
  });

  test('an English definition that starts with an Arabic word stays left-to-right', async ({page}) => {
    const projectPage = await openProject(page);
    await addEntry(page, {form: 'qmixed', definition: `${word} is a book.`});
    await projectPage.entriesList.filterByText('qmixed');
    const definition = page.locator('[dir]').filter({hasText: /^\s*\S+ is a book\.\s*$/});
    await expect(definition).toHaveCount(1);
    expect(await direction(definition)).toBe('ltr');
    await projectPage.entriesList.entryRows.filter({hasText: 'qmixed'}).first().click();
    await projectPage.entryView.waitForEntryLoaded();
    await expect(definition).not.toHaveCount(1); // the preview, too
    for (const text of await definition.all()) expect(await direction(text)).toBe('ltr');
  });

  test('an Arabic word that starts with Latin letters stays right-to-left in the word list and the heading', async ({page}) => {
    const projectPage = await openProject(page);
    await addEntry(page, {form: `qmixed ${word}`, formWs: 'ar'});
    await projectPage.entriesList.filterByText('qmixed');
    const row = projectPage.entriesList.entryRows.filter({hasNotText: 'Add to dictionary'}).first();
    expect(await charLeft(row, 'q')).toBeGreaterThan(await charLeft(row, 'ك'));

    await row.click();
    await projectPage.entryView.waitForEntryLoaded();
    const heading = page.locator('h2[title]').first();
    expect(await charLeft(heading, 'q')).toBeGreaterThan(await charLeft(heading, 'ك'));
  });

  test('the word list, the heading and the preview put the full stop at the end', async ({page}) => {
    const projectPage = await openProject(page);
    await addEntry(page, {form: `${word}.`, gloss: `${word}!`});
    await projectPage.entriesList.filterByText(word);
    const row = projectPage.entriesList.entryRows.filter({hasNotText: 'Add to dictionary'}).first();
    await expect(row).toContainText(`${word}!`);
    expect(await charLeft(row, '.')).toBeLessThan(await charLeft(row, 'ك'));
    expect(await charLeft(row, '!')).toBeLessThan(await charLeft(row.locator('div[dir]').first(), 'ك'));

    await row.click();
    await projectPage.entryView.waitForEntryLoaded();
    const heading = page.locator('h2[title]').first();
    expect(await charLeft(heading, '.')).toBeLessThan(await charLeft(heading, 'ك'));
    const preview = page.locator('strong').filter({hasText: word}).first();
    expect(await charLeft(preview, '.')).toBeLessThan(await charLeft(preview, 'ك'));
  });
});
