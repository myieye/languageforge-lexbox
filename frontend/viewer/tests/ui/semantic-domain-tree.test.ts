/* eslint-disable @typescript-eslint/naming-convention -- .NET writes the project template with these names */
import {readFileSync} from 'node:fs';
import {expect, test, type Locator, type Page} from '@playwright/test';

import {DemoProjectPage} from './demo-project.page';

const template = JSON.parse(
  readFileSync(new URL('../../../../backend/FwLite/LcmCrdt/Templates/blank-project-template.json', import.meta.url), 'utf8').replace(/^\uFEFF/, ''),
) as {SemanticDomains: {Id: string; Code: string; Name: {en: string}}[]};
const STANDARD_DOMAINS = template.SemanticDomains.map(({Id, Code, Name}): [string, string, string] => [Code, Name.en, Id]);

// The shapes a team's own domains can have
const OWN_DOMAINS = [
  ['2.9', 'Nine'],
  ['2.10', 'Ten'],
  ['2.10.3.7', 'Gap'],
  ['77.1', 'No parent'],
  ['Bark', 'Bark cloth'],
  ['3.99', ''],
  ['3.99.1', 'Below a nameless one'],
].map(([code, name], i) => [code, name, `00000000-0000-4000-8000-${String(i).padStart(12, '0')}`]);

test.describe('Semantic domain tree', () => {
  let projectPage: DemoProjectPage;
  let field: Locator;

  async function openPicker(page: Page, domainList = [...STANDARD_DOMAINS, ...OWN_DOMAINS]) {
    projectPage = new DemoProjectPage(page);
    await projectPage.goto();
    // Before anything reads the (lazily loaded) domains
    await page.evaluate((domains) => {
      window.__PLAYWRIGHT_UTILS__.demoApi.getSemanticDomains = () => Promise.resolve(domains.map(([code, name, id]) => ({
        id, code, name: Object.fromEntries(name ? [['en', name]] : []), abbreviation: {}, description: {}, predefined: true,
      })));
    }, domainList);
    await projectPage.entriesList.entryRows.filter({hasNotText: 'Add to dictionary'}).first().click();
    field = page.locator('[data-field-id="semanticDomains"]').getByRole('combobox');
    await expect(field).not.toContainText(/\d/);
    await field.click();
    await expect(highlighted(page)).toHaveCount(1);
  }

  function item(page: Page, name: string) {
    return page.getByRole('treeitem', {name, exact: true});
  }

  function highlighted(page: Page) {
    return page.locator('[data-command-item][aria-selected="true"]');
  }

  function filter(page: Page) {
    return page.getByPlaceholder('Filter...');
  }

  test('starts with the top level, and opens one level at a time without picking', async ({page}) => {
    await openPicker(page);
    const items = page.getByRole('treeitem');
    await expect(items).toHaveCount(11);
    await expect(items.first()).toHaveAccessibleName('1 Universe, creation');
    // Domains without a parent in the list are not lost
    await expect(items.nth(9)).toHaveAccessibleName('77.1 No parent');
    await expect(items.nth(10)).toHaveAccessibleName('Bark Bark cloth');

    const person = item(page, '2 Person');
    await expect(person).toHaveAttribute('aria-expanded', 'false');
    await person.getByRole('button', {name: 'Show items below 2 Person'}).click();
    await expect(person).toHaveAttribute('aria-expanded', 'true');
    await expect(person).not.toBeChecked();
    // By number
    await expect(items.nth(2)).toHaveAccessibleName('2.1 Body');
    await expect(item(page, '2.9 Nine').locator('xpath=../following-sibling::*[1]').getByRole('treeitem')).toHaveAccessibleName('2.10 Ten');
    await expect(item(page, '2.1 Body')).toHaveAttribute('aria-level', '2');

    // A gap in the codes
    await item(page, '2.10 Ten').getByRole('button').click();
    await expect(item(page, '2.10.3.7 Gap')).toHaveAttribute('aria-level', '3');

    await person.getByRole('button', {name: 'Hide items below 2 Person'}).click();
    await expect(items).toHaveCount(11);
    await expect(highlighted(page)).toHaveAccessibleName('2 Person');
  });

  test('a parent and its child are picked separately', async ({page}) => {
    await openPicker(page);
    await item(page, '2 Person').click();
    await expect(item(page, '2 Person')).toBeChecked();
    await expect(item(page, '2 Person')).toHaveAttribute('aria-expanded', 'false');
    await item(page, '2 Person').getByRole('button').click();
    await expect(item(page, '2.1 Body')).not.toBeChecked();
    await item(page, '2.1 Body').click();
    await item(page, '2 Person').click();
    await expect(item(page, '2.1 Body')).toBeChecked();
    await page.keyboard.press('Escape');
    await expect(field).toContainText('2.1 Body');
    await expect(field).not.toContainText('2 Person');

    // What was picked is on top with its path, and still at its place in the tree
    await field.click();
    const pinned = item(page, '2.1 Body, below Person');
    await expect(pinned).toBeChecked();
    await expect(highlighted(page)).toHaveCount(1);
    await item(page, '2 Person').getByRole('button').click();
    await expect(item(page, '2.1 Body')).toBeChecked();
    await item(page, '2.1 Body').click();
    await expect(pinned).not.toBeChecked();
    await expect(highlighted(page)).toHaveCount(1);
  });

  test('Ctrl+Enter unpicks a domain on top of the list', async ({page}) => {
    await openPicker(page);
    await item(page, '2 Person').click();
    await page.keyboard.press('Escape');
    await field.click();
    await expect(highlighted(page)).toBeChecked();
    await page.keyboard.press('Control+Enter');
    await expect(page.getByRole('tree')).toBeHidden();
    await expect(field).not.toContainText('2 Person');
  });

  test('a list that is too short to put picked domains on top has no closed levels to hide them', async ({page}) => {
    await openPicker(page, STANDARD_DOMAINS.filter(([code]) => ['1', '1.1', '1.2', '2'].includes(code)));
    const items = page.getByRole('listbox').getByRole('option');
    await expect(items).toHaveCount(4);
    await expect(items.nth(1)).toHaveAccessibleName('1.1 Sky');
    await items.nth(1).click();
    await page.keyboard.press('Escape');
    await field.click();
    await expect(items.nth(1)).toBeChecked();
  });

  test('the arrow keys walk through the tree', async ({page}) => {
    await openPicker(page);
    await expect(filter(page)).toBeFocused();
    await page.keyboard.press('ArrowDown');
    await expect(highlighted(page)).toHaveAccessibleName('2 Person');
    await page.keyboard.press('ArrowRight');
    await expect(item(page, '2.1 Body')).toBeVisible();
    await expect(highlighted(page)).toHaveAccessibleName('2 Person');
    await page.keyboard.press('ArrowRight');
    await expect(highlighted(page)).toHaveAccessibleName('2.1 Body');
    await expect(filter(page)).toHaveAttribute('aria-activedescendant', (await item(page, '2.1 Body').getAttribute('id'))!);
    await page.keyboard.press('ArrowDown');
    await expect(highlighted(page)).toHaveAccessibleName('2.2 Body functions');
    await page.keyboard.press('Enter');
    await expect(item(page, '2.2 Body functions')).toBeChecked();
    await page.keyboard.press('ArrowLeft');
    await expect(highlighted(page)).toHaveAccessibleName('2 Person');
    await page.keyboard.press('ArrowLeft');
    await expect(item(page, '2 Person')).toHaveAttribute('aria-expanded', 'false');
    await page.keyboard.press('ArrowLeft'); // nowhere to go
    await expect(highlighted(page)).toHaveAccessibleName('2 Person');
    await expect(filter(page)).toBeFocused();

    // Ctrl+Enter picks from the tree and closes
    await page.keyboard.press('Control+Enter');
    await expect(page.getByRole('tree')).toBeHidden();
    await expect(field).toContainText('2 Person');
    await expect(field).toContainText('2.2 Body functions');
  });

  test('the arrow keys follow the direction of the text', async ({page}) => {
    await openPicker(page);
    // bits-ui sets a direction on the popover itself
    await page.getByRole('tree').evaluate((el) => el.setAttribute('dir', 'rtl'));
    await page.keyboard.press('ArrowLeft');
    await expect(item(page, '1.1 Sky')).toBeVisible();
    await page.keyboard.press('ArrowRight');
    await expect(item(page, '1.1 Sky')).toBeHidden();
  });

  test('typing searches as before, and results say where they belong', async ({page}) => {
    await openPicker(page);
    await item(page, '1 Universe, creation').getByRole('button').click();
    await filter(page).fill('choir');
    await expect(page.getByRole('tree')).toBeHidden();
    const sing = page.getByRole('option', {name: '4.2.3.3 Sing, choir, below Social behavior, Social activity, Music', exact: true});
    await expect(sing).toContainText(/Social behavior › Social activity › Music/);
    await expect(sing).not.toHaveAttribute('aria-level');

    // Left and Right move the caret
    await page.keyboard.press('ArrowLeft');
    await page.keyboard.type('x');
    await expect(filter(page)).toHaveValue('choixr');

    // A code stands in for a missing name
    await filter(page).fill('nameless');
    await expect(page.getByRole('option').first()).toContainText('Language and thought › 3.99');

    // What was open still is
    await filter(page).fill('');
    await expect(item(page, '1.1 Sky')).toBeVisible();
  });

  test('opening a domain at the end of a page keeps what was below it, and shows the domains below it', async ({page}) => {
    await openPicker(page);
    for (const domain of ['1 Universe, creation', '2 Person', '3 Language and thought', '4 Social behavior', '5 Daily life']) {
      await item(page, domain).getByRole('button').click();
    }
    const list = page.getByRole('tree');
    await item(page, '9 Grammar').scrollIntoViewIfNeeded();
    const count = await page.getByRole('treeitem').count();
    const scrollTop = await list.evaluate((el) => el.scrollTop);
    expect(scrollTop).toBeGreaterThan(100);
    await expect(item(page, '9.1 General words')).toHaveCount(0);
    await item(page, '9 Grammar').getByRole('button').click();
    await expect.poll(() => page.getByRole('treeitem').count()).toBeGreaterThan(count);
    await expect(highlighted(page)).toHaveAccessibleName('9 Grammar');
    await expect(item(page, 'Bark Bark cloth')).toBeAttached();
    await expect(item(page, '9 Grammar')).toBeInViewport({ratio: 1});
    await expect(item(page, '9.4 Semantic constituents related to verbs')).toBeInViewport({ratio: 1});

    // Closing a domain doesn't move the list
    await item(page, '5 Daily life').scrollIntoViewIfNeeded();
    const scrollTopBeforeClosing = await list.evaluate((el) => el.scrollTop);
    expect(scrollTopBeforeClosing).toBeGreaterThan(100);
    await item(page, '5 Daily life').getByRole('button').click();
    await expect(item(page, '5.1 Household equipment')).toBeHidden();
    await expect(highlighted(page)).toHaveAccessibleName('5 Daily life');
    expect(await list.evaluate((el) => el.scrollTop)).toBe(scrollTopBeforeClosing);
  });

  test('works by touch on a small phone', async ({page}) => {
    await page.setViewportSize({width: 320, height: 568});
    await openPicker(page);
    const button = item(page, '2 Person').getByRole('button');
    const box = (await button.boundingBox())!;
    expect(box.width).toBeGreaterThanOrEqual(44);
    expect(box.height).toBeGreaterThanOrEqual(44);
    await button.click();
    await item(page, '2.1 Body').click();
    await expect(item(page, '2.1 Body')).toBeChecked();
    expect(await page.getByRole('tree').evaluate((el) => el.scrollWidth - el.clientWidth)).toBe(0);
    await page.getByRole('button', {name: 'Done'}).click();
    await expect(field).toContainText('2.1 Body');

    // The highlight doesn't stay on a domain that is closed again
    await field.click();
    await expect(highlighted(page)).toHaveCount(1);
  });

  test('opening the lowest domain on a phone shows what is below it', async ({page}) => {
    await page.setViewportSize({width: 393, height: 727});
    await openPicker(page);
    await item(page, '6 Work and occupation').getByRole('button').click();
    await expect(item(page, '6.1 Work')).toBeInViewport({ratio: 1});
    await expect(item(page, '6.4 Hunt and fish')).toBeInViewport({ratio: 1});
    await expect(item(page, '6 Work and occupation')).toBeInViewport({ratio: 1});
  });

  test('the filter shows the path in search results too', async ({page}) => {
    await openPicker(page);
    await page.keyboard.press('Escape');
    await page.getByRole('button', {name: 'Toggle filters'}).click();
    await page.getByRole('combobox').filter({hasText: 'Any semantic domain'}).click();
    await filter(page).fill('4.2.3.3');
    await expect(page.getByRole('option').first()).toHaveAccessibleName('4.2.3.3 Sing, below Social behavior, Social activity, Music');
  });

  test('opening a word loads no domains before their picker is opened', async ({page}) => {
    projectPage = new DemoProjectPage(page);
    await projectPage.goto();
    await page.evaluate(() => {
      const {demoApi} = window.__PLAYWRIGHT_UTILS__;
      const getSemanticDomains = demoApi.getSemanticDomains.bind(demoApi);
      Object.assign(window, {domainLoads: 0});
      demoApi.getSemanticDomains = () => {
        (window as unknown as {domainLoads: number}).domainLoads++;
        return getSemanticDomains();
      };
    });
    function loads() {
      return page.evaluate(() => (window as unknown as {domainLoads: number}).domainLoads);
    }
    await projectPage.entriesList.entryRows.filter({hasNotText: 'Add to dictionary'}).first().click();
    field = page.locator('[data-field-id="semanticDomains"]').getByRole('combobox');
    await expect(field).toBeVisible();
    await page.waitForTimeout(500);
    expect(await loads()).toBe(0);

    await field.click();
    await expect(highlighted(page)).toHaveCount(1);
    expect(await loads()).toBe(1);
  });
});
