import {expect, test, type Page} from '@playwright/test';
import {DemoProjectPage} from './demo-project.page';

// From demo-custom-fields.ts. "ambuka" (lexeme form ambuk) is the only word with texts in them.
const REGION = '3b0c6c1e-7a1b-5f0e-9c55-2f6f1d0a9b01';

for (const viewport of [{width: 1280, height: 900}, {width: 390, height: 844}]) {
  test.describe(`Custom fields, ${viewport.width} px wide`, () => {
    test.use({viewport});
    let projectPage: DemoProjectPage;

    test.beforeEach(async ({page}) => {
      projectPage = new DemoProjectPage(page);
      await projectPage.goto();
    });

    function headwords() {
      return projectPage.entriesList.entryRows.locator('h2');
    }

    async function openFilters(page: Page) {
      await page.getByRole('button', {name: 'Toggle filters'}).click();
      await expect(page.getByPlaceholder('Filter for...').or(page.getByRole('button', {name: /^Is (not )?empty$/}))).toBeVisible();
    }

    async function pick(page: Page, trigger: RegExp, option: string) {
      await page.getByLabel(trigger).click();
      await page.getByRole('option', {name: option, exact: true}).click();
      await expect(page.getByRole('option')).toHaveCount(0);
    }

    const FIELD = /^Field: /;
    const ANY_OP = /^(Contains|Is (not )?empty( in an? (meaning|example))?)$/;

    /** As a sync would bring it */
    async function changeRegion(page: Page, change: 'delete' | 'not synced') {
      await page.evaluate(async ({id, change}) => {
        const {demoApi, setCustomFields} = window.__PLAYWRIGHT_UTILS__;
        const fields = await demoApi.getCustomFieldDefinitions();
        setCustomFields(change === 'delete' ? fields.filter(f => f.id !== id) : fields.map(f => f.id === id ? {...f, valuesAreSynced: false} : f));
      }, {id: REGION, change});
    }

    test('a search finds their text and says in which field', async ({page}) => {
      await projectPage.entriesList.searchInput.fill('along the river');
      await page.getByRole('button', {name: /1 more result.*In definitions, examples, notes and custom fields/s}).click();
      const row = projectPage.entriesList.table.locator('[data-more-row] [role="row"]');
      await expect(row).toHaveCount(1);
      await expect(row).toContainText('ambuk');
      await expect(row).toContainText(/Region · En/i);
      await expect(row).toContainText('Along the river');
    });

    test('a search finds a note and says so', async ({page}) => {
      await projectPage.entriesList.searchInput.fill('nice to see you');
      await page.getByRole('button', {name: /1 more result.*In definitions, examples, notes and custom fields/s}).click();
      const row = projectPage.entriesList.table.locator('[data-more-row] [role="row"]');
      await expect(row).toHaveCount(1);
      await expect(row).toContainText('lambe');
      await expect(row).toContainText(/Note · En/i);
      await expect(row).toContainText('nice to see you here');
      const button = page.getByRole('button', {name: /more result/});
      await expect(button).toHaveCount(0);
      expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true);
    });

    // One menu or two a test: WebKit on CI needs seconds for each
    test('the filter finds text, and is named above the list', async ({page}) => {
      await openFilters(page);
      await pick(page, FIELD, 'Region');
      await page.getByPlaceholder('Filter for...').fill('RIVER');
      await page.keyboard.press('Escape');
      await expect(headwords()).toHaveText([/^\s*ambuka\s*$/]);
      await expect(page.getByRole('button', {name: 'Remove filter: Region: Contains “RIVER”'})).toBeVisible();
    });

    test('the filter finds filled fields', async ({page}) => {
      await openFilters(page);
      await pick(page, FIELD, 'Region');
      await pick(page, ANY_OP, 'Is not empty');
      await expect(page.getByPlaceholder('Filter for...')).toHaveCount(0);
      await page.keyboard.press('Escape');
      await expect(page.getByRole('button', {name: 'Remove filter: Region: Is not empty'})).toBeVisible();
      await expect(headwords()).toHaveText([/^\s*ambuka\s*$/]);
    });

    test('the filter finds empty fields', async ({page}) => {
      const all = await projectPage.api.countListedEntries();
      await openFilters(page);
      await pick(page, FIELD, 'Region');
      await pick(page, ANY_OP, 'Is empty');
      await page.keyboard.press('Escape');
      await expect(page.getByTestId('results-line')).toContainText(`${(all - 1).toLocaleString('en')} words`);
    });

    test('another field keeps “Is empty”, and the label says what one is enough of', async ({page}) => {
      await openFilters(page);
      await pick(page, FIELD, 'Region');
      await pick(page, ANY_OP, 'Is empty');
      await pick(page, FIELD, 'Speaker');
      await expect(page.getByLabel(ANY_OP)).toHaveText('Is empty in an example');
      await pick(page, FIELD, 'Plural');
      await expect(page.getByLabel(ANY_OP)).toHaveText('Is empty in a meaning');
      await pick(page, FIELD, 'Gloss');
      await expect(page.getByLabel(ANY_OP)).toHaveText('Is empty in a meaning');
    });

    test('a custom field drops a comparison it does not have', async ({page}) => {
      await openFilters(page);
      await page.getByLabel('Contains', {exact: true}).click();
      await page.getByRole('option', {name: 'Starts with'}).click();
      await pick(page, FIELD, 'Region');
      await expect(page.getByLabel('Contains', {exact: true})).toBeVisible();
    });

    test('removing an emptiness filter does not bring back the text typed before', async ({page}) => {
      await openFilters(page);
      await pick(page, FIELD, 'Region');
      await page.getByPlaceholder('Filter for...').fill('river');
      await pick(page, ANY_OP, 'Is not empty');
      await page.keyboard.press('Escape');
      await page.getByRole('button', {name: 'Remove filter: Region: Is not empty'}).click();
      await expect(page.getByTestId('active-filters')).toHaveCount(0);
      await expect(headwords().nth(3)).toBeVisible();
    });

    test('the filter comes back after a reload', async ({page}) => {
      await openFilters(page);
      await pick(page, FIELD, 'Region');
      await pick(page, ANY_OP, 'Is not empty');
      await page.keyboard.press('Escape');
      await expect(headwords()).toHaveText([/^\s*ambuka\s*$/]);

      await page.reload();
      await expect(page.getByRole('button', {name: 'Remove filter: Region: Is not empty'})).toBeVisible();
      await expect(headwords()).toHaveText([/^\s*ambuka\s*$/]);
    });

    for (const change of ['delete', 'not synced'] as const) {
      test(`a field in use is dropped from the filter and the choices: ${change}`, async ({page}) => {
        await openFilters(page);
        await pick(page, FIELD, 'Region');
        await pick(page, ANY_OP, 'Is not empty');
        await page.keyboard.press('Escape');
        await expect(headwords()).toHaveText([/^\s*ambuka\s*$/]);

        await changeRegion(page, change);
        await expect(page.getByTestId('active-filters')).toHaveCount(0);
        await expect(headwords().nth(3)).toBeVisible();

        await openFilters(page);
        await expect(page.getByPlaceholder('Filter for...')).toHaveValue('');
        await page.getByLabel(FIELD).click();
        await expect(page.getByRole('option', {name: 'Praise name'})).toBeVisible();
        await expect(page.getByRole('option', {name: 'Region'})).toHaveCount(0);
        await expect(page.getByRole('option', {name: 'Date collected'})).toHaveCount(0);
      });
    }

    test('without custom fields nothing speaks of them', async ({page}) => {
      await page.evaluate(() => window.__PLAYWRIGHT_UTILS__.setCustomFields([]));
      await openFilters(page);
      await expect(page.getByRole('checkbox', {name: 'Also search definitions, examples and notes'})).toBeVisible();
      await page.getByLabel(FIELD).click();
      await expect(page.getByRole('option')).toHaveText(['Word', 'Display as', 'Gloss', 'Definition', 'Example sentence', 'Example translation', 'Note']);
    });
  });
}
