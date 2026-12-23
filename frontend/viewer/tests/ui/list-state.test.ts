import {expect, test, type Page} from '@playwright/test';

import type {IEntry, IFilterQueryOptions} from '$lib/dotnet-types';
import {MorphTypeKind} from '$lib/dotnet-types/generated-types/MiniLcm/Models/MorphTypeKind';
import {DemoProjectPage} from './demo-project.page';

const PHONE = {width: 375, height: 740};

let projectPage: DemoProjectPage;
let page: Page;

test.beforeEach(async ({page: testPage}) => {
  page = testPage;
  projectPage = new DemoProjectPage(page);
  await projectPage.goto();
});

/** The demo ignores the morph type filter, which the backends apply. */
async function applyMorphTypeFilter(): Promise<void> {
  await page.evaluate(() => {
    const api = window.__PLAYWRIGHT_UTILS__.demoApi as unknown as {getFilteredEntries: (query?: string, options?: IFilterQueryOptions) => IEntry[]};
    const filtered = api.getFilteredEntries.bind(api);
    api.getFilteredEntries = (query, options) => {
      const kinds = [...(options?.filter?.gridifyFilter ?? '').matchAll(/MorphType=(\w+)/g)].map(match => match[1]);
      return filtered(query, options).filter(entry => !kinds.length || kinds.includes(entry.morphType));
    };
  });
}

async function createWords(prefix: string, count: number): Promise<string[]> {
  const ids: string[] = [];
  for (let i = 1; i <= count; i++) ids.push((await projectPage.api.createEntryWithForms({seh: `${prefix}${i}`})).id);
  return ids;
}

async function filterMissing(label: string): Promise<void> {
  await page.getByRole('button', {name: 'Toggle filters'}).click();
  await page.getByRole('button', {name: 'Entries missing...'}).click();
  await page.getByRole('option', {name: label}).click();
  await page.keyboard.press('Escape');
}

// Phone or desktop is decided when the view opens.
async function openOnPhone(): Promise<void> {
  await page.setViewportSize(PHONE);
  await projectPage.goto();
}

function resultsLine() { return page.getByTestId('results-line'); }
function headwords() { return projectPage.entriesList.entryRows.filter({hasNotText: 'Add to dictionary'}).locator('h2'); }
function openHeadword(text: string) { return page.locator('header h2').filter({hasText: text}); }
function nextWord() { return page.getByRole('button', {name: 'Next word'}); }
function previousWord() { return page.getByRole('button', {name: 'Previous word'}); }
function listSearch() { return projectPage.entriesList.searchInput; }

test.describe('Words hidden by a filter', () => {
  test('a suffix the view hides is announced, and Show all brings it back', async () => {
    await applyMorphTypeFilter();
    await projectPage.api.createEntryWithForms({seh: 'qhidden'}, MorphTypeKind.Suffix);
    const status = projectPage.entriesList.table.getByRole('status');

    await listSearch().fill('qhidden');
    await expect(status).toContainText('No words found');
    await expect(status).toContainText('1 hidden by this view.');
    await status.getByRole('button', {name: 'Show all'}).click();
    await expect(headwords()).toHaveCount(1);
    await expect(listSearch()).toHaveValue('qhidden');
    await expect(resultsLine()).toHaveText('1 word');

    await listSearch().fill('');
    await expect(resultsLine()).toHaveCount(0);
  });

  test('a longer list says how many words it shows and how many the user\'s filter hides', async () => {
    await createWords('qcount', 3);
    await listSearch().fill('qcount');
    await expect(resultsLine()).toHaveText('3 words');
    const [first] = await headwords().allTextContents();
    await page.evaluate(async (hw) => {
      const api = window.__PLAYWRIGHT_UTILS__.demoApi;
      const [entry] = await api.searchEntries(hw, {offset: 0, count: 1} as never);
      await api.createSense(entry.id, {id: crypto.randomUUID(), entryId: entry.id, gloss: {en: 'x'}, definition: {}, semanticDomains: [], exampleSentences: [], pictures: []});
    }, first);

    await filterMissing('Senses');
    await expect(headwords()).toHaveCount(2);
    await expect(resultsLine()).toContainText(/2 words\s*·\s*1 hidden by filters\./);
    await resultsLine().getByRole('button', {name: 'Clear filters'}).click();
    await expect(headwords()).toHaveCount(3);
    await expect(resultsLine()).toHaveText('3 words');
    await expect(listSearch()).toHaveValue('qcount');
  });

  test('Pictures is one of the things a word can miss', async () => {
    await filterMissing('Pictures');
    await page.getByRole('button', {name: 'Toggle filters'}).click();
    await expect(page.getByRole('button', {name: 'Missing: Pictures'})).toBeVisible();
  });
});

test.describe('The list is as it was left', () => {
  async function setUp(): Promise<void> {
    await createWords('qkept', 3);
    await listSearch().fill('qkept');
    await filterMissing('Senses');
    await page.getByTestId('sort-menu-trigger').click();
    await page.getByText('Headword Z-A').click(); // a menu on desktop, a drawer on a phone
    await expect(headwords()).toHaveText(['qkept3', 'qkept2', 'qkept1']);
    await headwords().nth(1).click();
    await expect(openHeadword('qkept2')).toBeVisible();
  }

  async function expectKept(): Promise<void> {
    await expect(listSearch()).toHaveValue('qkept');
    await expect(page.getByTestId('sort-menu-trigger')).toHaveText('Headword Z-A');
    await expect(page.getByRole('button', {name: 'Toggle filters'}).locator('.i-mdi-filter')).toBeVisible();
  }

  test('after a trip to another page', async () => {
    await setUp();
    await page.getByRole('button', {name: 'Dashboard'}).click();
    await expect(projectPage.entriesList.table).toHaveCount(0);
    await page.getByRole('button', {name: 'Browse'}).click();

    await expectKept();
    await expect(headwords()).toHaveText(['qkept3', 'qkept2', 'qkept1']);
    await expect(projectPage.entriesList.selectedEntry).toContainText('qkept2');
    await expect(openHeadword('qkept2')).toBeVisible();
    // Restored text must not come back selected, or the next key would replace it.
    expect(await listSearch().evaluate((input: HTMLInputElement) =>
      document.activeElement !== input || input.selectionStart === input.selectionEnd)).toBe(true);

    await test.step('Back goes to the page before, not through the restored selection', async () => {
      await page.goBack();
      await expect(projectPage.entriesList.table).toHaveCount(0);
    });
  });

  test('after a reload', async () => {
    await setUp();
    // the demo's entries are gone after a reload, the state is not
    await page.reload();
    await expect(listSearch()).toBeVisible();
    await expectKept();
  });

  test('on a phone it comes back as the list, not the open word', async () => {
    await openOnPhone();
    await setUp();
    await page.goBack();
    await expect(listSearch()).toBeVisible();
    await page.getByRole('button', {name: 'Toggle Sidebar'}).first().click();
    await page.getByRole('button', {name: 'Dashboard'}).click();
    await expect(projectPage.entriesList.table).toHaveCount(0);
    await page.getByRole('button', {name: 'Toggle Sidebar'}).first().click();
    await page.getByRole('button', {name: 'Browse'}).click();
    await expect(listSearch()).toBeVisible();
    await expect(projectPage.entriesList.selectedEntry).toContainText('qkept2');
  });

  test('a word deleted meanwhile is not selected again', async () => {
    await setUp();
    await page.getByRole('button', {name: 'Dashboard'}).click();
    await expect(projectPage.entriesList.table).toHaveCount(0);
    await page.evaluate(async () => {
      const api = window.__PLAYWRIGHT_UTILS__.demoApi;
      const [entry] = await api.searchEntries('qkept2', {offset: 0, count: 1} as never);
      await api.deleteEntry(entry.id);
    });
    await page.getByRole('button', {name: 'Browse'}).click();
    await expect(headwords()).toHaveText(['qkept3', 'qkept1']);
    await expect(page.getByText('Select a word to view details')).toBeVisible();
  });
});
