import {expect, test, type Page} from '@playwright/test';

import type {DemoReversalEntry} from '$project/demo/in-memory-demo-api';
import {DemoProjectPage} from './demo-project.page';

const LITE = 'Meaning index';

test.describe('Reversal index', () => {
  let projectPage: DemoProjectPage;
  /** Senses of the first demo entries, one per entry */
  let words: {entryId: string, senseId: string, headword: string}[];

  test.beforeEach(async ({page}) => {
    projectPage = new DemoProjectPage(page);
    await projectPage.goto();
    words = await page.evaluate(async () => {
      const entries = await window.__PLAYWRIGHT_UTILS__.demoApi.getEntries();
      return entries.filter(e => e.senses.length && e.lexemeForm.seh && !e.citationForm.seh).slice(0, 40)
        .map(e => ({entryId: e.id, senseId: e.senses[0].id, headword: e.lexemeForm.seh}));
    });
  });

  async function setIndexes(page: Page, indexes: Record<string, DemoReversalEntry[]>) {
    await page.evaluate(data => window.__PLAYWRIGHT_UTILS__.demoApi.setReversalIndexes(data), indexes);
  }
  function menuItem(page: Page) {
    return page.getByRole('button', {name: LITE, exact: true});
  }
  async function open(page: Page, indexes: Record<string, DemoReversalEntry[]>) {
    await setIndexes(page, indexes);
    if (page.viewportSize()!.width < 768) await page.getByRole('button', {name: 'Toggle sidebar'}).first().click();
    await menuItem(page).click();
    await expect(page.getByRole('heading', {name: LITE})).toBeVisible();
  }
  function list(page: Page) {
    return page.getByRole('list', {name: LITE});
  }
  function rows(page: Page) {
    return page.locator('[data-index]');
  }
  function search(page: Page) {
    return page.getByRole('textbox', {name: 'Search meanings'});
  }
  function many(count: number): DemoReversalEntry[] {
    return Array.from({length: count}, (_, i) => ({id: `r${i}`, text: `word ${String(i).padStart(5, '0')}`, senseIds: [words[i % words.length].senseId]}));
  }
  function small(): DemoReversalEntry[] {
    return [
    {id: 'fruit', text: 'fruit', senseIds: [words[0].senseId, words[1].senseId], subentries: [
      {id: 'pear', text: 'pear', senseIds: [words[2].senseId]},
      {id: 'citrus', text: 'citrus', subentries: [{id: 'lime', text: 'lime', senseIds: [words[3].senseId]}]},
    ]},
    {id: 'stone', text: 'stone'},
    {id: 'none', senseIds: [words[4].senseId]},
    ];
  }

  test('a project without reversal entries shows nothing new, and one that gets some by a sync does', async ({page}) => {
    await expect(page.getByRole('button', {name: 'Activity'}).or(page.getByRole('button', {name: 'Tasks'})).first()).toBeVisible();
    await expect(menuItem(page)).toHaveCount(0);

    await setIndexes(page, {en: small()});
    await expect(menuItem(page)).toBeVisible();
  });

  test('the menu item also shows when the first entries come from another device', async ({page}) => {
    await expect(page.getByRole('button', {name: 'Browse'})).toBeVisible();
    await expect(menuItem(page)).toHaveCount(0);

    await page.evaluate(data => window.__PLAYWRIGHT_UTILS__.demoApi.setReversalIndexes(data, 'another device'), {en: small()});
    await expect(menuItem(page)).toBeVisible();
  });

  test('a link to it in a project without reversal entries explains itself', async ({page}) => {
    await page.goto('/testing/project-view/reversal');
    await expect(page.getByText('This project has no meaning index')).toBeVisible();
  });

  test('shows words, subentries below their entry, and says what is missing', async ({page}) => {
    await open(page, {en: small()});

    await expect(rows(page)).toHaveCount(3);
    const fruit = rows(page).nth(0);
    await expect(fruit.getByRole('link')).toHaveCount(4);
    await expect(fruit.getByRole('link').first()).toContainText(words[0].headword);
    await expect(fruit.locator('[data-reversal-id="citrus"] [data-reversal-id="lime"]').getByRole('link')).toContainText(words[3].headword);
    // a heading for its subentries needs no remark
    await expect(fruit.getByText('No linked words')).toHaveCount(0);
    await expect(rows(page).nth(1)).toContainText('No linked words');
    await expect(rows(page).nth(2)).toContainText('No text');
    await expect(rows(page).nth(2).getByRole('link')).toHaveCount(1);
  });

  test('uses the terms of FieldWorks in the Classic view', async ({page}) => {
    await open(page, {en: small()});
    await page.getByRole('button', {name: 'Browse'}).click();
    await page.locator('.i-mdi-layers').first().click();
    await page.getByRole('radio', {name: 'FieldWorks Classic'}).click();
    await page.keyboard.press('Escape');
    await page.getByRole('button', {name: 'Reversal index'}).click();

    await expect(page.getByRole('heading', {name: 'Reversal index'})).toBeVisible();
    await expect(rows(page).nth(1)).toContainText('No linked senses');
    await expect(page.getByRole('textbox', {name: 'Search reversal entries'})).toBeVisible();
  });

  test('a word opens beside the list, and other words of the list after it', async ({page}) => {
    await open(page, {en: small()});
    await rows(page).nth(0).getByRole('link').nth(1).click();

    await projectPage.entryView.waitForEntryLoaded();
    await expect(await projectPage.entryView.getLexemeInput()).toHaveValue(words[1].headword);
    await expect(rows(page).nth(0).getByRole('link').nth(1)).toHaveAttribute('aria-current', 'true');
    await expect(page.locator('a[aria-current]')).toHaveCount(1);

    await rows(page).nth(0).getByRole('link').nth(2).click();
    await expect(await projectPage.entryView.getLexemeInput()).toHaveValue(words[2].headword);
  });

  test('search finds subentries and folds the others, and clearing it brings all back', async ({page}) => {
    await open(page, {en: small()});
    await search(page).fill('lime');

    await expect(rows(page)).toHaveCount(1);
    await expect(page.getByRole('status').filter({hasText: '1 result'})).toHaveCount(1);
    await expect(rows(page)).toContainText('fruit');
    await expect(rows(page)).toContainText('lime');
    await expect(rows(page)).not.toContainText('pear');
    await page.getByRole('button', {name: 'Show 1 more below this'}).click();
    await expect(rows(page)).toContainText('pear');

    await search(page).fill('nothing like this');
    await expect(page.getByText('No meanings found')).toBeVisible();
    await page.getByRole('button', {name: 'Clear', exact: true}).click();
    await expect(search(page)).toBeFocused();
    await expect(rows(page)).toHaveCount(3);
  });

  test('an entry with many words shows five and the rest on demand', async ({page}) => {
    await open(page, {en: [{id: 'thing', text: 'thing', senseIds: words.slice(0, 30).map(w => w.senseId)}]});
    await expect(rows(page).getByRole('link')).toHaveCount(5);

    await page.getByRole('button', {name: 'Show 25 more'}).click();
    await expect(rows(page).getByRole('link')).toHaveCount(30);
    await expect(rows(page).getByRole('link').nth(5)).toBeFocused();
  });

  test('the language can be changed and is remembered', async ({page}) => {
    await open(page, {pt: [{id: 'fruta', text: 'fruta'}], en: small()});
    await expect(page.getByTestId('reversal-language')).toHaveAccessibleName('Language: English');
    await expect(rows(page)).toHaveCount(3);

    await page.getByTestId('reversal-language').click();
    await page.getByRole('menuitem', {name: 'Portuguese'}).click();
    await expect(rows(page)).toHaveCount(1);
    await expect(rows(page)).toContainText('fruta');
    await search(page).fill('fruit');
    await expect(page.getByText('No meanings found in Portuguese')).toBeVisible();

    await projectPage.page.getByRole('button', {name: 'Browse'}).click();
    await menuItem(page).click();
    await expect(page.getByTestId('reversal-language')).toHaveAccessibleName('Language: Portuguese');
    await expect(search(page)).toHaveValue('');
  });

  test('another language closes the open word, and stays chosen', async ({page}) => {
    await open(page, {en: small(), pt: [{id: 'fruta', text: 'fruta'}]});
    async function choose(language: string) {
      await page.getByTestId('reversal-language').click();
      await page.getByRole('menuitem', {name: language}).click();
    }
    await choose('Portuguese');
    await expect(rows(page)).toContainText('fruta');
    await choose('English');
    await expect(rows(page)).toHaveCount(3);
    await search(page).fill('fruit');
    await expect(rows(page)).toHaveCount(1);
    await rows(page).getByRole('link').first().click();
    await projectPage.entryView.waitForEntryLoaded();
    await search(page).fill('fru');

    await choose('Portuguese');

    await expect(rows(page)).toContainText('fruta');
    await expect(page.getByText('Select a word to view details')).toBeVisible();
    // going back in the history, which would bring the old values, comes a moment later
    await page.waitForTimeout(500);
    await expect(page.getByTestId('reversal-language')).toHaveAccessibleName('Language: Portuguese');
    await expect(search(page)).toHaveValue('fru');
  });

  test('another search starts at the top', async ({page}) => {
    await open(page, {en: many(500)});
    await expect(rows(page).first()).toContainText('word 00000');
    await list(page).evaluate(el => el.scrollTop = 6000);
    await expect.poll(async () => Number(await rows(page).first().getAttribute('data-index'))).toBeGreaterThan(20);

    await search(page).fill('word 00');

    await expect(rows(page).filter({hasText: 'word 00000'})).toBeInViewport();
  });

  test('Ctrl+click leaves opening the word in a new tab to the browser', async ({page}) => {
    await open(page, {en: small()});
    const link = rows(page).first().getByRole('link').first();
    const [newTab] = await Promise.all([page.context().waitForEvent('page'), link.click({modifiers: ['ControlOrMeta']})]);

    await expect(page.getByText('Select a word to view details')).toBeVisible();
    expect(newTab.url()).toContain(`entryId=${words[0].entryId}`);
  });

  test('20,000 entries scroll to the end with few of them in the page', async ({page}) => {
    await open(page, {en: many(20_000)});
    await expect(rows(page).first()).toContainText('word 00000');
    await expect(rows(page).first()).toHaveAttribute('aria-setsize', '20000');

    const listElem = list(page);
    await expect.poll(async () => {
      await listElem.evaluate(el => el.scrollTop = el.scrollHeight);
      return rows(page).last().getAttribute('aria-posinset');
    }).toBe('20000');
    await expect(rows(page).last()).toContainText('word 19999');
    await expect(rows(page).last()).toBeInViewport();
    expect(await rows(page).count()).toBeLessThan(60);
  });

  test('a sync refreshes the rows without moving the list', async ({page}) => {
    await open(page, {en: many(500)});
    await expect(rows(page).first()).toContainText('word 00000');
    await list(page).evaluate(el => el.scrollTop = 6000);
    // the rows at the top stay for a moment
    await expect.poll(async () => Number(await rows(page).first().getAttribute('data-index'))).toBeGreaterThan(20);
    const row = rows(page).filter({hasText: 'word 00'}).nth(6);
    await expect(row).toBeVisible();
    const id = (await row.locator('[data-reversal-id]').getAttribute('data-reversal-id'))!;
    const before = await list(page).evaluate(el => el.scrollTop);

    const changed = many(500);
    changed.find(e => e.id === id)!.text += ' changed';
    await setIndexes(page, {en: changed});

    await expect(page.locator(`[data-reversal-id="${id}"]`)).toContainText('changed');
    // a jump would come a moment after the new rows
    await page.waitForTimeout(500);
    await expect(page.locator(`[data-reversal-id="${id}"]`)).toBeInViewport();
    expect(Math.abs(await list(page).evaluate(el => el.scrollTop) - before)).toBeLessThan(50);
  });

  test('works with the keyboard alone, and scrolling away keeps the focus', async ({page}) => {
    await open(page, {en: many(500)});
    await expect(rows(page).first().getByRole('link')).toBeVisible();
    await page.keyboard.press('ControlOrMeta+f');
    await expect(search(page)).toBeFocused();
    await expect.poll(async () => {
      await page.keyboard.press('Tab');
      return page.evaluate(() => document.activeElement?.closest('[data-index]')?.getAttribute('data-index'));
    }).toBe('0');

    await page.keyboard.press('Tab');
    await list(page).evaluate(el => el.scrollTop = 20_000);
    await expect(rows(page).filter({hasText: 'word 00001'})).toHaveCount(1);
    await expect(rows(page).filter({hasText: 'word 00001'}).getByRole('link')).toBeFocused();
    await page.keyboard.press('Enter');
    await expect(await projectPage.entryView.getLexemeInput()).toHaveValue(words[1].headword);
  });

  test('text of either direction reads in its own direction', async ({page}) => {
    await open(page, {ar: [{id: 'apple', text: 'تفاح (أحمر)', senseIds: [words[0].senseId]}]});

    const text = rows(page).locator('bdi[lang="ar"]');
    await expect(text).toHaveText('تفاح (أحمر)');
    expect(await text.evaluate(el => getComputedStyle(el).direction)).toBe('rtl');
    expect(await rows(page).getByRole('link').locator('bdi').first().evaluate(el => getComputedStyle(el).direction)).toBe('ltr');
    await search(page).fill('تفاح');
    expect(await search(page).evaluate(el => getComputedStyle(el).direction)).toBe('rtl');
    await expect(rows(page)).toHaveCount(1);
  });

  test.describe('on a phone', () => {
    test.use({viewport: {width: 360, height: 740}});

    for (const way of ['the close button', 'Back']) {
      test(`${way} returns to the same search and place`, async ({page}) => {
        await open(page, {en: many(300)});
        await search(page).fill('word 00');
        await expect(rows(page).first()).toBeVisible();
        const text = 'word 00055';
        const link = rows(page).filter({hasText: text}).getByRole('link');
        function scrollTop() {
          return list(page).evaluate(el => el.scrollTop);
        }
        let before = NaN;
        await expect(async () => {
          await list(page).evaluate(el => {
            const shown = [...el.querySelectorAll<HTMLElement>('[data-index]')].map(row => ({index: Number(row.dataset.index), top: row.offsetTop, height: row.offsetHeight}));
            el.scrollTop = shown[0].top + (55 - shown[0].index) * shown[0].height;
          });
          await expect(link).toBeInViewport({timeout: 1000});
          // Rows that load above move the list a moment later, and click() scrolls to a link that is partly hidden.
          // Both would change the place between measuring it and the click.
          before = await scrollTop();
          await page.waitForTimeout(500);
          expect(await scrollTop()).toBe(before);
          await expect(list(page).locator('[data-skeleton]')).toHaveCount(0, {timeout: 1000});
          await expect(link).toBeInViewport({ratio: 1, timeout: 1000});
        }).toPass();
        await link.click();
        await projectPage.entryView.waitForEntryLoaded();
        await expect(list(page)).toBeHidden();

        if (way === 'Back') await page.goBack();
        else await page.getByRole('button', {name: 'Close', exact: true}).first().click();

        await expect(list(page)).toBeVisible();
        await expect(search(page)).toHaveValue('word 00');
        await expect(rows(page).filter({hasText: text}).getByRole('link')).toBeFocused();
        expect(Math.abs(await scrollTop() - before)).toBeLessThan(5);
      });
    }

    test('long texts and deep subentries fit', async ({page}) => {
      function deep(level: number): DemoReversalEntry {
        return {id: `d${level}`, text: `level ${level} ${'x'.repeat(60)}`, senseIds: [words[level].senseId], subentries: level < 6 ? [deep(level + 1)] : []};
      }
      await open(page, {en: [deep(0)]});
      await expect(page.locator('[data-reversal-id="d6"]')).toBeVisible();
      expect(await list(page).evaluate(el => el.scrollWidth - el.clientWidth)).toBe(0);
      expect((await page.locator('[data-reversal-id="d6"]').boundingBox())!.width).toBeGreaterThan(200);
    });
  });
});
