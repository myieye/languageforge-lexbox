import {expect, test, type Page} from '@playwright/test';

import {DemoProjectPage} from './demo-project.page';

test.describe('The word list by keyboard', () => {
  let projectPage: DemoProjectPage;

  test.beforeEach(async ({page}) => {
    projectPage = new DemoProjectPage(page);
    await projectPage.goto();
  });

  function word(page: Page, name: string) {
    return page.locator('header').getByRole('heading', {name});
  }

  function gloss(page: Page, index = 0) {
    return page.locator('[data-field-id="gloss"]').first().getByRole('textbox').nth(index);
  }

  function slowSearch(page: Page) {
    return page.evaluate(() => {
      const api = window.__PLAYWRIGHT_UTILS__.demoApi;
      const search = api.searchEntries.bind(api);
      api.searchEntries = async (...args) => {
        await new Promise(resolve => setTimeout(resolve, 800));
        return search(...args);
      };
    });
  }

  test('after a word is deleted, the focus is on the one in its place, and the next can go too', async ({page}) => {
    for (const word of ['qrow1', 'qrow2', 'qrow3', 'qrow4']) await projectPage.api.createEntryWithForms({seh: word});
    await projectPage.entriesList.searchInput.fill('qrow');
    const rows = projectPage.entriesList.entryRows.filter({hasText: /^\s*qrow\d/});
    await expect(rows).toHaveCount(4);

    for (const [deleted, next] of [['qrow2', 'qrow3'], ['qrow3', 'qrow4']]) {
      const row = rows.filter({hasText: deleted});
      await row.focus();
      await row.click({button: 'right'});
      await page.getByRole('menuitem', {name: 'Delete word'}).focus();
      await page.keyboard.press('Enter');
      const dialog = page.getByRole('alertdialog');
      // It takes the focus a moment after it opens, sooner than anybody can press a key but not than a test
      await expect(dialog).toBeFocused();
      await dialog.getByRole('button', {name: /^Delete/}).focus();
      await page.keyboard.press('Enter');
      await expect(row).toHaveCount(0);
      await expect(rows.filter({hasText: next})).toBeFocused();
    }
    await page.keyboard.press('ArrowUp');
    await expect(rows.filter({hasText: 'qrow1'})).toBeFocused();
  });

  test('a word that somebody else deletes takes no focus from the search box', async ({page}) => {
    const {searchInput} = projectPage.entriesList;
    const {id} = await projectPage.api.createEntryWithForms({seh: 'qrow1'});
    await searchInput.fill('qrow');
    await expect(projectPage.entriesList.entryWithText('qrow1')).toBeVisible();
    await searchInput.focus();
    await page.evaluate(id => window.__PLAYWRIGHT_UTILS__.demoApi.deleteEntry(id), id);
    await expect(page.getByText('No words found')).toBeVisible();
    await expect(searchInput).toBeFocused();
  });

  test('the list is one Tab stop, both ways', async ({page}) => {
    const {entryRows: rows, searchInput} = projectPage.entriesList;
    await searchInput.focus();
    async function tabUntilInList(key: string) {
      for (let i = 0; i < 12; i++) {
        await page.keyboard.press(key);
        if (await projectPage.entriesList.table.evaluate(table => table.contains(document.activeElement))) return;
      }
      throw new Error('never reached the list');
    }
    await tabUntilInList('Tab');
    await expect(rows.first()).toBeFocused();
    await page.keyboard.press('ArrowDown');
    await expect(rows.nth(1)).toBeFocused();
    const name = (await rows.nth(1).locator('span').first().textContent())!.trim();
    await page.keyboard.press('Enter');
    await expect(word(page, name)).toBeVisible();
    await expect(page.locator('[data-field-id="lexemeForm"]').getByRole('textbox').first()).toBeFocused();

    // back to the list, on the open word, and out of it with one Tab
    await tabUntilInList('Shift+Tab');
    await expect(rows.nth(1)).toBeFocused();
    await page.keyboard.press('Shift+Tab');
    expect(await projectPage.entriesList.table.evaluate(table => table.contains(document.activeElement))).toBe(false);
    await page.keyboard.press('Tab');
    await expect(rows.nth(1)).toBeFocused();
    await page.keyboard.press('Tab');
    expect(await projectPage.entriesList.table.evaluate(table => table.contains(document.activeElement))).toBe(false);
    expect(await page.evaluate(() => document.activeElement !== document.body)).toBe(true);
  });

  test('Tab passes over rows that are still loading', async ({page}) => {
    const {skeletons, table} = projectPage.entriesList;
    await page.evaluate(() => {
      window.__PLAYWRIGHT_UTILS__.demoApi.getEntries = () => new Promise(() => undefined);
      window.__PLAYWRIGHT_UTILS__.demoApi.searchEntries = () => new Promise(() => undefined);
    });
    await projectPage.entriesList.scrollToPixels(20_000);
    await expect(skeletons.first()).toBeVisible();
    await table.focus();
    await page.keyboard.press('Tab');
    expect(await table.evaluate(table => table.contains(document.activeElement))).toBe(false);
  });

  test('Down goes from the search box to the results, also when they come later', async ({page}) => {
    const {entryRows: rows, searchInput} = projectPage.entriesList;
    await slowSearch(page);
    await page.keyboard.press('ControlOrMeta+f');
    await page.keyboard.type('nyumba');
    await page.keyboard.press('ArrowDown');
    await expect(searchInput).toBeFocused();
    await expect(rows.first()).toBeFocused({timeout: 10_000});
    await expect(rows.first()).toContainText('nyumba');
    await page.keyboard.press('Enter');
    await expect(word(page, 'nyumba')).toBeVisible();
  });

  test('Enter right after Down opens the result, once it has come', async ({page}) => {
    await slowSearch(page);
    await page.keyboard.press('ControlOrMeta+f');
    await page.keyboard.type('nyumba');
    await page.keyboard.press('ArrowDown');
    await page.keyboard.press('Enter');
    await expect(word(page, 'nyumba')).toBeVisible({timeout: 10_000});
    await expect(page.locator('[data-field-id="lexemeForm"]').getByRole('textbox').first()).toBeFocused();
  });

  test('typing on after Down and Enter opens nothing', async ({page}) => {
    const {searchInput, entryRows: rows} = projectPage.entriesList;
    await slowSearch(page);
    await page.keyboard.press('ControlOrMeta+f');
    await page.keyboard.type('nyum');
    await page.keyboard.press('ArrowDown');
    await page.keyboard.press('Enter');
    await page.keyboard.type('ba');
    await expect(rows.first()).toContainText('nyumba');
    await page.waitForTimeout(1500);
    await expect(searchInput).toBeFocused();
    await expect(projectPage.entriesList.selectedEntry).toHaveCount(0);
  });

  test('Down goes to the open word when it is among the results', async ({page}) => {
    await page.keyboard.press('ControlOrMeta+e');
    await expect(page.getByRole('dialog').locator('[data-field-id="lexemeForm"] input').first()).toBeFocused();
    await page.keyboard.type('zzopen');
    await page.keyboard.press('Enter');
    await expect(word(page, 'zzopen')).toBeVisible();
    await page.keyboard.press('ControlOrMeta+f');
    await page.keyboard.type('zzo');
    await page.keyboard.press('ArrowDown');
    await expect(projectPage.entriesList.selectedEntry).toBeFocused();
    await expect(projectPage.entriesList.selectedEntry).toContainText('zzopen');
  });

  test('typing on after Down stays in the search box', async ({page}) => {
    const {searchInput, entryRows: rows} = projectPage.entriesList;
    await page.keyboard.press('ControlOrMeta+f');
    await page.keyboard.type('nyum');
    await page.keyboard.press('ArrowDown');
    await page.keyboard.type('ba');
    await expect(searchInput).toHaveValue('nyumba');
    await expect(rows.first()).toContainText('nyumba');
    await page.waitForTimeout(500);
    await expect(searchInput).toBeFocused();
  });

  test('typing on after Down stays in the search box also when the results are slow', async ({page}) => {
    const {searchInput, entryRows: rows} = projectPage.entriesList;
    await slowSearch(page);
    await page.keyboard.press('ControlOrMeta+f');
    await page.keyboard.type('nyum');
    await page.keyboard.press('ArrowDown');
    await page.waitForTimeout(400);
    await page.keyboard.type('ba');
    await expect(rows.first()).toContainText('nyumba');
    await page.waitForTimeout(1500);
    await expect(searchInput).toBeFocused();
    await expect(searchInput).toHaveValue('nyumba');
  });

  test('Down belongs to an input method while it is composing', async ({page}) => {
    const {searchInput} = projectPage.entriesList;
    await searchInput.focus();
    const taken = await searchInput.evaluate(input => [{isComposing: true}, {keyCode: 229}].map(composing =>
      !input.dispatchEvent(new KeyboardEvent('keydown', {key: 'ArrowDown', bubbles: true, cancelable: true, ...composing}))));
    expect(taken).toEqual([false, false]);
    await page.waitForTimeout(300);
    await expect(searchInput).toBeFocused();
  });

  test('Tab into a list that is still loading: the arrow keys work once it has', async ({page}) => {
    const {entryRows: rows, table} = projectPage.entriesList;
    await page.evaluate(() => {
      const api = window.__PLAYWRIGHT_UTILS__.demoApi;
      for (const name of ['getEntries', 'searchEntries'] as const) {
        const load = api[name].bind(api) as (...args: unknown[]) => Promise<never>;
        api[name] = async (...args: unknown[]) => {
          await new Promise(resolve => setTimeout(resolve, 2500));
          return load(...args);
        };
      }
    });
    await projectPage.entriesList.scrollToPixels(20_000);
    await expect(projectPage.entriesList.skeletons.first()).toBeVisible();
    await page.keyboard.press('ControlOrMeta+f');
    for (let i = 0; i < 12 && !await table.evaluate(table => table === document.activeElement); i++) await page.keyboard.press('Tab');
    await expect(table).toBeFocused();
    await expect(projectPage.entriesList.skeletons).toHaveCount(0, {timeout: 10_000});
    await page.keyboard.press('ArrowDown');
    await expect(rows.and(page.locator(':focus'))).toHaveCount(1);
  });

  test('the next word opens at the same field, a word picked in the list at the first', async ({page}) => {
    const {entryRows: rows} = projectPage.entriesList;
    await rows.nth(0).click();
    await expect(gloss(page, 1)).toBeVisible();
    await gloss(page, 1).focus();
    const names = await Promise.all([1, 2, 3].map(async i => (await rows.nth(i).locator('span').first().textContent())!.trim()));
    await page.keyboard.press('Alt+PageDown');
    await expect(word(page, names[0])).toBeVisible();
    await expect(gloss(page, 1)).toBeFocused();
    // twice, faster than words load
    await page.keyboard.press('Alt+PageDown');
    await page.keyboard.press('Alt+PageDown');
    await expect(word(page, names[2])).toBeVisible();
    await expect(gloss(page, 1)).toBeFocused();
    await rows.nth(0).press('Enter');
    await expect(page.locator('[data-field-id="lexemeForm"]').getByRole('textbox').first()).toBeFocused();
  });

  test('a new word opens as a whole, and Tab goes to its first field, wherever the focus was', async ({page}) => {
    await projectPage.entriesList.entryRows.first().click();
    await gloss(page).focus();
    await page.keyboard.press('ControlOrMeta+e');
    await expect(page.getByRole('dialog').locator('[data-field-id="lexemeForm"] input').first()).toBeFocused();
    await page.keyboard.type('zznew');
    await page.keyboard.press('Enter');
    await expect(word(page, 'zznew')).toBeVisible();
    await expect(page.getByRole('dialog')).toHaveCount(0);
    await page.waitForTimeout(500);
    await expect(page.getByRole('group', {name: 'zznew'})).toBeFocused();
    await page.keyboard.press('Tab');
    await expect(page.locator('[data-field-id="lexemeForm"]').getByRole('textbox').first()).toBeFocused();
  });

  test('closing the dialog after one word after another opens the last one, and types into nothing', async ({page}) => {
    await projectPage.entriesList.entryRows.first().click();
    await gloss(page).focus();
    await page.keyboard.press('ControlOrMeta+e');
    const dialog = page.getByRole('dialog');
    await expect(dialog.locator('[data-field-id="lexemeForm"] input').first()).toBeFocused();
    await page.keyboard.type('zznew');
    await page.keyboard.press('ControlOrMeta+Enter');
    await expect(dialog.getByText('Added "zznew"')).toBeVisible();
    await page.keyboard.press('Escape');
    await expect(dialog).toHaveCount(0);
    await page.keyboard.type('letters');
    await expect(word(page, 'zznew')).toBeVisible();
    await expect(page.getByRole('group', {name: 'zznew'})).toBeFocused();
    await expect(page.locator('[data-field-id="lexemeForm"]').getByRole('textbox').first()).toHaveValue('zznew');
  });
});
