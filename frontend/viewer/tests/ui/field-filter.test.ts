import {expect, test, type Page} from '@playwright/test';
import {ViewBase} from '$lib/dotnet-types/generated-types/MiniLcm/Models/ViewBase';
import {DemoProjectPage} from './demo-project.page';

for (const viewport of [{width: 1280, height: 900}, {width: 390, height: 844}]) {
  test.describe(`Filter by one field, ${viewport.width} px wide`, () => {
    test.use({viewport});
    let projectPage: DemoProjectPage;

    test.beforeEach(async ({page}) => {
      projectPage = new DemoProjectPage(page);
      await projectPage.goto();
    });

    const FIELD = /^Field: /;
    const OP = /^(Contains|Starts with|Ends with|Equals|Not equal|Is (not )?empty.*)$/;

    function headwords() {
      return projectPage.entriesList.entryRows.locator('h2');
    }

    async function openFilters(page: Page) {
      await page.getByRole('button', {name: 'Toggle filters'}).click();
      await expect(page.getByLabel(FIELD)).toBeVisible();
    }

    async function pick(page: Page, trigger: RegExp, option: string) {
      await page.getByLabel(trigger).click();
      await page.getByRole('option', {name: option, exact: true}).click();
      await expect(page.getByRole('option')).toHaveCount(0);
    }

    async function selectView(page: Page, name: string) {
      await page.locator('button:has(.i-mdi-layers)').filter({visible: true}).first().click();
      await page.getByRole('radio', {name}).click();
      await page.keyboard.press('Escape');
    }

    async function filterBy(page: Page, field: string, op: string, text?: string) {
      await openFilters(page);
      // Affixes too: what the view hides is not the subject here
      await page.getByRole('button', {name: 'Show all', exact: true}).last().click();
      await pick(page, FIELD, field);
      if (op !== 'Contains') await pick(page, OP, op);
      if (text) await page.getByPlaceholder('Filter for...').fill(text);
      else await expect(page.getByPlaceholder('Filter for...')).toHaveCount(0);
      await page.keyboard.press('Escape');
    }

    // One of each kind: the clauses of every field are in list-query.test.ts
    for (const [field, op, text, headword] of [
      ['Definition', 'Contains', 'CROSS a body of water', 'ambuka'],
      ['Example sentence', 'Starts with', 'mbava aba', 'ba'],
      ['Example translation', 'Ends with', 'ladrao roubou.', 'ba'],
      ['Note', 'Equals', 'hello', 'a-'],
    ]) {
      test(`${field}: ${op}`, async ({page}) => {
        await filterBy(page, field, op, text);
        await expect(headwords()).toHaveText([new RegExp(`^\\s*${headword}\\s*$`)]);
        await expect(page.getByRole('button', {name: `Remove filter: ${field}: ${op} “${text}”`})).toBeVisible();
      });
    }

    test('“Is empty” says that one meaning is enough, and finds words where another has text', async ({page}) => {
      const {expected, mixed} = await page.evaluate(async () => {
        const {demoApi} = window.__PLAYWRIGHT_UTILS__;
        const options = {offset: 0, count: 10_000, order: {field: 'Headword', writingSystem: 'default', ascending: true}, matchDiacritics: false} as never;
        const words = (await demoApi.getEntries(options)).filter(e => e.senses.some(s => !Object.keys(s.definition).length));
        return {expected: words.length, mixed: words.filter(e => e.senses.some(s => Object.keys(s.definition).length)).length};
      });
      expect(mixed).toBeGreaterThan(0);
      await filterBy(page, 'Definition', 'Is empty in a meaning');
      await expect(page.getByRole('button', {name: 'Remove filter: Definition: Is empty in a meaning'})).toBeVisible();
      await expect(page.getByTestId('results-line')).toContainText(`${expected.toLocaleString('en')} words`);
    });

    test('“Is not empty” for a field of the word', async ({page}) => {
      await filterBy(page, 'Note', 'Is not empty');
      await expect(headwords()).toHaveCount(8);
      await page.getByRole('button', {name: 'Remove filter: Note: Is not empty'}).click();
      await expect(page.getByTestId('active-filters')).toHaveCount(0);
      await expect(headwords().nth(9)).toBeVisible();
    });

    test('goes back to “Contains” for a field that has no “Not equal”', async ({page}) => {
      await openFilters(page);
      await pick(page, OP, 'Not equal');
      await pick(page, FIELD, 'Gloss');
      await expect(page.getByLabel('Not equal', {exact: true})).toBeVisible();
      await pick(page, FIELD, 'Definition');
      await expect(page.getByLabel('Contains', {exact: true})).toBeVisible();
      await page.getByLabel(OP).click();
      await expect(page.getByRole('option', {name: 'Equals', exact: true})).toBeVisible();
      await expect(page.getByRole('option', {name: 'Not equal'})).toHaveCount(0);
    });

    test('offers only what the view shows, and keeps the filter that is on', async ({page}) => {
      await filterBy(page, 'Note', 'Is not empty');
      await page.evaluate(async (base) => {
        function fields(...fieldIds: string[]) {
          return fieldIds.map(fieldId => ({fieldId}));
        }
        await window.__PLAYWRIGHT_UTILS__.addCustomView({
          id: crypto.randomUUID(), name: 'Few fields', base,
          entryFields: fields('lexemeForm'), senseFields: fields('gloss', 'definition'), exampleFields: fields('sentence'),
        });
      }, ViewBase.FwLite);
      await selectView(page, 'Few fields');
      await expect(page.getByRole('button', {name: 'Remove filter: Note: Is not empty'})).toBeVisible();
      await expect(headwords()).toHaveCount(8);

      await openFilters(page);
      await page.getByLabel(FIELD).click();
      const names = ['Word', 'Gloss', 'Definition', 'Example sentence', 'Note'];
      for (const name of names) await expect(page.getByRole('option', {name, exact: true})).toBeVisible();
      for (const name of ['Display as', 'Example translation']) await expect(page.getByRole('option', {name, exact: true})).toHaveCount(0);
      await page.getByRole('option', {name: 'Gloss', exact: true}).click();
      await page.getByLabel(FIELD).click();
      await expect(page.getByRole('option', {name: 'Definition', exact: true})).toBeVisible();
      await expect(page.getByRole('option', {name: 'Note', exact: true})).toHaveCount(0);
    });
  });
}

test.describe('Filter by one field with the largest text of a phone', () => {
  test.skip(({browserName}) => browserName !== 'chromium', 'Only Chromium can imitate the text size of a phone');
  test.use({isMobile: true, hasTouch: true, viewport: {width: 360, height: 640}});

  test('the field and its languages can be read', async ({page}) => {
    // Android's web view enlarges texts, but no boxes. Chromium does the same for text-size-adjust.
    await page.addInitScript(() => addEventListener('DOMContentLoaded', () => {
      const style = document.createElement('style');
      style.textContent = 'html { text-size-adjust: 200% !important; }';
      document.documentElement.append(style);
    }));
    await new DemoProjectPage(page).goto();
    await page.getByRole('button', {name: 'Toggle filters'}).tap();
    const field = page.getByLabel(/^Field: /);
    for (const name of ['Word', 'Definition', 'Example translation']) {
      if (name !== 'Word') {
        await field.tap();
        await page.getByRole('option', {name, exact: true}).tap();
        await expect(page.getByRole('option')).toHaveCount(0);
      }
      await field.scrollIntoViewIfNeeded();
      const label = field.getByText(name, {exact: true});
      expect(await label.evaluate(element => getComputedStyle(element).fontSize)).toBe('28px');
      expect(await label.evaluate(element => element.scrollWidth - element.clientWidth), name).toBeLessThanOrEqual(0);
      for (const select of [field, page.getByRole('button', {name: /^Any w/i})]) await expect(select).toBeInViewport({ratio: 1});
    }

    await page.getByLabel('Contains', {exact: true}).tap();
    const empty = page.getByRole('option', {name: 'Is not empty in an example'});
    await empty.scrollIntoViewIfNeeded();
    await expect(empty).toBeInViewport({ratio: 1});
    expect(await empty.evaluate(option => option.closest('[data-slot="select-content"]')!.getBoundingClientRect().right)).toBeLessThanOrEqual(360);
    await empty.tap();
    const op = page.getByLabel('Is not empty in an example', {exact: true});
    const [button, label] = await Promise.all([op, op.getByText('Is not empty')].map(async element => (await element.boundingBox())!));
    expect(label.x + label.width).toBeLessThanOrEqual(button.x + button.width);

    await page.keyboard.press('Escape');
    const name = page.getByTestId('active-filters').getByText('Example translation: Is not empty in an example');
    await expect(name).toBeInViewport({ratio: 1});
    expect(await name.evaluate(element => element.scrollWidth - element.clientWidth)).toBeLessThanOrEqual(0);
  });
});
