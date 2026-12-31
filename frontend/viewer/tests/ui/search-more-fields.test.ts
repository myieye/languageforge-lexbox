import {expect, test, type Locator, type Page} from '@playwright/test';

import {ViewBase} from '$lib/dotnet-types/generated-types/MiniLcm/Models/ViewBase';
import {DemoProjectPage} from './demo-project.page';

// Words that are in no other demo entry, so the counts below are exactly these entries.
const DEFINITION_WORD = 'qzdefword';
const TRANSLATION_WORD = 'qztransword';

async function createEntry(page: Page, headword: string, definition: string, translation?: string): Promise<void> {
  await page.evaluate(async ({headword, definition, translation}) => {
    const senseId = crypto.randomUUID();
    await window.__PLAYWRIGHT_UTILS__.demoApi.createEntry({
      id: crypto.randomUUID(),
      lexemeForm: {seh: headword},
      citationForm: {},
      note: {},
      literalMeaning: {},
      morphType: 'Stem' as never,
      components: [],
      complexForms: [],
      variantOf: [],
      variants: [],
      complexFormTypes: [],
      publishIn: [],
      homographNumber: 0,
      senses: [{
        id: senseId,
        entryId: '',
        gloss: {en: 'thing'},
        definition: {en: {spans: [{text: definition, ws: 'en'}]}},
        semanticDomains: [],
        pictures: [],
        exampleSentences: translation ? [{
          id: crypto.randomUUID(),
          senseId,
          sentence: {seh: {spans: [{text: 'Mwana ali pano', ws: 'seh'}]}},
          translations: [{id: crypto.randomUUID(), text: {en: {spans: [{text: translation, ws: 'en'}]}}}],
        }] : [],
      }],
    }, {includeComplexFormsAndComponents: true, autoAddMainPublication: false});
  }, {headword, definition, translation});
}

test.describe('Results from definitions and examples', () => {
  let projectPage: DemoProjectPage;

  test.beforeEach(async ({page}) => {
    projectPage = new DemoProjectPage(page);
    await projectPage.goto();
    await createEntry(page, 'qzmoreone', `a thing of ${DEFINITION_WORD} kind`);
    await createEntry(page, 'qzmoretwo', 'another thing', `The child has a ${TRANSLATION_WORD} here`);
    await createEntry(page, 'qzmorethree', `one more ${DEFINITION_WORD}`);
  });

  function parts(page: Page) {
    const list = projectPage.entriesList;
    const label = list.table.locator('[data-more-label]');
    return {
      list,
      label,
      button: label.getByRole('button'),
      moreRows: list.table.locator('[data-more-row] [role="row"]'),
      filtersToggle: page.getByRole('button', {name: 'Toggle filters'}),
      checkbox: page.getByRole('checkbox', {name: 'Also search definitions, examples, notes and custom fields'}),
    };
  }

  test('the button says how many there are, and pressing it lists them under a label', async ({page}) => {
    const {list, label, button, moreRows} = parts(page);

    await test.step('Under 3 letters nothing is offered', async () => {
      await list.searchInput.fill('qz');
      await expect(list.entryRows.first()).toContainText('qzmore');
      await expect(label).toHaveCount(0);
    });

    await test.step('The button comes after the word results and the create row', async () => {
      await list.searchInput.fill(DEFINITION_WORD);
      await expect(button).toContainText('2 more results');
      await expect(button).toContainText('In definitions, examples, notes and custom fields');
      await expect(list.table.getByRole('status')).toContainText(/No (entries|words) found/);
      await expect(moreRows).toHaveCount(0);
      const createRow = list.entryRows.filter({hasText: 'Add to dictionary'});
      expect((await createRow.boundingBox())!.y).toBeLessThan((await button.boundingBox())!.y);
      await expect(page.getByRole('status').filter({hasText: '2 more results. In definitions, examples, notes and custom fields'})).toHaveCount(1);
    });

    await test.step('Pressing it shows the rows, each with the text that matched, and moves focus to the label', async () => {
      await button.focus();
      await page.keyboard.press('Enter');
      await expect(moreRows).toHaveCount(2);
      await expect(button).toHaveCount(0);
      await expect(label).toContainText('2 more results');
      await expect(label).toBeFocused();
      await expect(moreRows.filter({hasText: 'qzmoreone'})).toContainText(`a thing of ${DEFINITION_WORD} kind`);
      // the list hides new rows until it has measured them, and Tab skips what is hidden
      await expect(moreRows.first()).toBeVisible();
      await page.keyboard.press('Tab');
      await expect(moreRows.first()).toBeFocused();
    });

    await test.step('A row that does not show the match gets a line that does', async () => {
      await list.searchInput.fill(TRANSLATION_WORD);
      await expect(moreRows).toHaveCount(1);
      await expect(moreRows.getByTestId('match-line')).toContainText('Translation');
      await expect(moreRows.getByTestId('match-line')).toContainText(`The child has a ${TRANSLATION_WORD} here`);
    });

    await test.step('Selecting a row opens its entry', async () => {
      await moreRows.first().click();
      await expect(moreRows.first()).toHaveAttribute('aria-selected', 'true');
      await expect(page.locator('[data-field-id="lexemeForm"] input').first()).toHaveValue('qzmoretwo');
    });
  });

  test('from the label Up goes to the row above it, and Down to the first one under it', async ({page}) => {
    const {list, label, button, moreRows} = parts(page);
    await list.searchInput.fill(DEFINITION_WORD);
    await expect(async () => {
      // hidden until the list has measured it, and until then the focus stays in the search box, where Enter does something else
      await button.focus();
      await expect(button).toBeFocused({timeout: 300});
    }).toPass({timeout: 5000});
    await page.keyboard.press('Enter');
    await expect(moreRows.first()).toBeVisible();
    await expect(label).toBeFocused();
    // The list hides new rows until it has measured them, and a hidden row can't take the focus
    async function pressUntilFocused(key: string, row: Locator) {
      await expect(async () => {
        await label.focus();
        await page.keyboard.press(key);
        await expect(row).toBeFocused({timeout: 300});
      }).toPass({timeout: 5000});
    }
    await pressUntilFocused('ArrowUp', list.entryRows.filter({hasText: 'Add to dictionary'}));
    await pressUntilFocused('ArrowDown', moreRows.first());
  });

  test('the first word is not cut off after showing more results that fit on the screen', async ({page}) => {
    const {list, button, moreRows} = parts(page);
    await page.setViewportSize({width: 1280, height: 900});
    for (const word of ['qzfitone', 'qzfittwo', 'qzfitthree']) await createEntry(page, word, 'a thing');
    await createEntry(page, 'qzother', 'like qzfit');
    await list.searchInput.fill('qzfit');
    await button.click();
    await expect(moreRows).toHaveCount(1);
    await expect(moreRows.first()).toBeInViewport({ratio: 1});

    await page.waitForTimeout(500); // for the list to give up on a scroll that it has no room for
    for (const search of ['', 'nyumba']) {
      await list.filterByText(search);
      const top = (await list.table.boundingBox())!.y;
      // the rows above were measured, which must not leave the list shifted
      await expect(list.entryRows.first()).toBeVisible();
      expect((await list.entryRows.first().boundingBox())!.y, `after “${search}”`).toBeGreaterThanOrEqual(top);
    }
  });

  test('three letters are enough', async ({page}) => {
    const {list, button} = parts(page);
    await createEntry(page, 'word', 'a qzy thing');
    await list.searchInput.fill('qzy');
    await expect(button).toContainText('1 more result');
  });

  test('a search with nothing in definitions or examples offers no button', async ({page}) => {
    const {list, label} = parts(page);
    await list.searchInput.fill('zzqx-no-such-word');
    await expect(list.table.getByRole('status')).toContainText(/No (entries|words) found/);
    await expect(label).toHaveCount(0);
  });

  test('the filters checkbox is partly checked after the button, checked by the user, and only then remembered', async ({page}) => {
    const {list, label, button, moreRows, filtersToggle, checkbox} = parts(page);

    await test.step('Unchecked to start with', async () => {
      await filtersToggle.click();
      await expect(checkbox).toHaveAttribute('aria-checked', 'false');
      await page.keyboard.press('Escape');
    });

    await test.step('The button turns it on for this search only', async () => {
      await list.searchInput.fill(DEFINITION_WORD);
      await button.click();
      await expect(moreRows).toHaveCount(2);
      await filtersToggle.click();
      await expect(checkbox).toHaveAttribute('aria-checked', 'mixed');
      await expect(page.getByText('On for this search, from "more results".')).toBeVisible();
      await page.keyboard.press('Escape');

      // a new search keeps it, emptying the search box ends it
      await list.searchInput.fill(TRANSLATION_WORD);
      await expect(moreRows).toHaveCount(1);
      await list.searchInput.fill('');
      await list.searchInput.fill(DEFINITION_WORD);
      await expect(button).toBeVisible();
      await expect(moreRows).toHaveCount(0);
    });

    await test.step('Checking the box keeps it on for every search, without a button', async () => {
      await filtersToggle.click();
      await expect(checkbox).toHaveAttribute('aria-checked', 'false');
      await checkbox.click();
      await expect(checkbox).toHaveAttribute('aria-checked', 'true');
      await page.keyboard.press('Escape');
      await expect(moreRows).toHaveCount(2);
      await expect(button).toHaveCount(0);

      await list.searchInput.fill('');
      await list.searchInput.fill(TRANSLATION_WORD);
      await expect(moreRows).toHaveCount(1);
      await expect(button).toHaveCount(0);

      // always on, a search without such results ends as any search does: no label
      await list.searchInput.fill('zzqx-no-such-word');
      await expect(list.table.getByRole('status')).toContainText(/No (entries|words) found/);
      await expect(label).toHaveCount(0);
    });

    await test.step('The choice is saved for the project', async () => {
      // a reload keeps the search, a new start of the app does not
      await page.evaluate(() => sessionStorage.clear());
      await page.reload();
      await projectPage.waitFor();
      await filtersToggle.click();
      await expect(checkbox).toHaveAttribute('aria-checked', 'true');
    });

    await test.step('Unchecking brings the button back', async () => {
      await checkbox.click();
      await expect(checkbox).toHaveAttribute('aria-checked', 'false');
      await page.keyboard.press('Escape');
      // the entries of this test were made before the reload; the demo project is back to its own
      await createEntry(page, 'qzmoreone', `a thing of ${DEFINITION_WORD} kind`);
      await list.searchInput.fill(DEFINITION_WORD);
      await expect(button).toContainText('1 more result');
    });
  });

  test('the filters say in the words of the view where the other results are', async ({page}) => {
    const {filtersToggle, checkbox} = parts(page);
    const description = /are listed after the (entries|words)/;
    await filtersToggle.click();
    await expect(checkbox).toBeVisible();
    await expect(page.getByText(description)).toContainText('after the words');
    await page.keyboard.press('Escape');
    await page.locator('main').getByRole('button', {name: 'View options'}).first().click();
    await page.getByRole('radio', {name: 'FieldWorks Classic'}).click();
    await page.keyboard.press('Escape');
    await filtersToggle.click();
    await expect(page.getByText(description)).toContainText('after the entries');
  });

  test('a word result that matched in a gloss the row does not show gets a line that does', async ({page}) => {
    const {list} = parts(page);
    // the row shows the definition, so the gloss "thing" that found it is hidden
    await list.searchInput.fill('thing');
    const hidden = list.entryRows.filter({hasText: 'qzmorethree'}).first();
    await expect(hidden.getByTestId('match-line')).toContainText('Gloss');
    await expect(hidden.getByTestId('match-line')).toContainText('thing');
    // this one's definition has the word too, so its row already shows it
    const shown = list.entryRows.filter({hasText: 'qzmoretwo'}).first();
    await expect(shown).toContainText('another thing');
    await expect(shown.getByTestId('match-line')).toHaveCount(0);
  });

  test('a match in a field that the view hides still gets a line that shows it', async ({page}) => {
    const {list, button, moreRows} = parts(page);
    await page.evaluate(view => window.__PLAYWRIGHT_UTILS__.addCustomView(view), {
      id: crypto.randomUUID(),
      name: 'Only words',
      base: ViewBase.FwLite,
      entryFields: [{fieldId: 'lexemeForm'}],
      senseFields: [],
      exampleFields: [],
    });
    await page.locator('button:has(.i-mdi-layers)').first().click();
    await page.getByRole('radio', {name: 'Only words'}).click();
    await page.keyboard.press('Escape');

    await list.searchInput.fill('another');
    await button.click();
    const row = moreRows.filter({hasText: 'qzmoretwo'});
    // the row itself has only the word now
    await expect(row.getByTestId('match-line')).toHaveText(/Definition.*another thing/);
    await expect(row.getByText('another thing')).toHaveCount(1);

    await list.searchInput.fill('thing');
    // first: the extra row of the last search can still be there for a moment
    const wordRow = list.entryRows.filter({hasText: 'qzmoretwo'}).first();
    await expect(wordRow.getByTestId('match-line')).toHaveText(/Gloss.*thing/);
  });

  test('a space around the search text changes nothing', async ({page}) => {
    const {list, button} = parts(page);
    await list.searchInput.fill(` ${DEFINITION_WORD} `);
    await expect(button).toContainText('2 more results');
    // two letters and a space are not three letters
    await list.searchInput.fill('qz ');
    await expect(list.entryRows.first()).toContainText('qzmore');
    await expect(button).toHaveCount(0);
  });

  /** Makes the demo API fail for searches in the extra fields until `extraFails` is unset. */
  async function failExtraFields(page: Page, method: 'searchEntries' | 'countEntries'): Promise<void> {
    await page.evaluate((method) => {
      const api = window.__PLAYWRIGHT_UTILS__.demoApi;
      const flags = window as unknown as {extraFails: boolean};
      flags.extraFails = true;
      const original = api[method].bind(api) as (...args: unknown[]) => Promise<never>;
      function failing(query: string | undefined, options?: {searchFields?: number}): Promise<unknown> {
        return options?.searchFields && flags.extraFails ? Promise.reject(new Error('extra fields failed')) : original(query, options);
      }
      Object.assign(api, {[method]: failing});
    }, method);
  }

  test('"Show selected" jumps back to a selected entry among the extra results', async ({page}) => {
    test.setTimeout(60_000);
    const {list, button, moreRows} = parts(page);
    for (let i = 0; i < 25; i++) await createEntry(page, `qzmany${String(i).padStart(2, '0')}`, `many qzscrollword ${i}`);
    await list.searchInput.fill('qzscrollword');
    await button.click();
    await expect(moreRows.first()).toBeVisible();
    const target = moreRows.filter({hasText: 'qzmany01'});
    await target.click();
    await expect(target).toHaveAttribute('aria-selected', 'true');
    await expect(list.showSelectedButton).toHaveCount(0);

    await moreRows.first().hover();
    await page.mouse.wheel(0, 3000);
    await expect(target).not.toBeInViewport();
    await expect(list.showSelectedButton).toBeVisible();
    await list.showSelectedButton.click();
    await expect(target).toBeInViewport();
    await expect(list.showSelectedButton).toHaveCount(0);

    await test.step('Still after the results are loaded again', async () => {
      await createEntry(page, 'qzmany99', 'many qzscrollword 99');
      await expect(page.locator('[data-more-label]')).toContainText('26 more results');
      await expect(target).toBeInViewport();
      await moreRows.first().hover();
      await page.mouse.wheel(0, 3000);
      await expect(list.showSelectedButton).toBeVisible();
    });

    await test.step('A search that does not find it offers no jump', async () => {
      await list.searchInput.fill(DEFINITION_WORD);
      await expect(moreRows).toHaveCount(2);
      await expect(list.showSelectedButton).toHaveCount(0);
    });
  });

  test('a selected entry among the extra results stays in view when the results are reordered', async ({page}) => {
    test.setTimeout(60_000);
    const {list, button, moreRows} = parts(page);
    // more than one batch, so the entry's new place isn't among the rows that load first
    for (let i = 0; i < 70; i++) await createEntry(page, `qzmany${String(i).padStart(2, '0')}`, `many qzscrollword ${i}`);
    await list.searchInput.fill('qzscrollword');
    await button.click();
    const target = moreRows.filter({hasText: 'qzmany01'});
    await target.click();
    await expect(target).toHaveAttribute('aria-selected', 'true');
    const entryId = new URL(page.url()).searchParams.get('entryId')!;
    const scrollTop = await list.getScrollTop();

    await test.step('Another sort order', async () => {
      await page.getByTestId('sort-menu-trigger').click();
      // Headword is listed ascending then descending
      await page.getByRole('menuitem', {name: 'Headword'}).last().click();
      await expect.poll(() => list.getScrollTop()).toBeGreaterThan(scrollTop + 2000);
      await expect(target).toBeInViewport();
      await expect(list.showSelectedButton).toHaveCount(0);
    });

    await test.step('An edit that moves it', async () => {
      const {updatedHeadword} = await projectPage.api.updateEntryHeadwordPrepend(await projectPage.api.getEntryIndex(entryId), 'zzz');
      await expect(moreRows.first()).toContainText(updatedHeadword);
      await expect(moreRows.first()).toBeInViewport();
      await expect(list.showSelectedButton).toHaveCount(0);
    });

    await test.step('Not after scrolling away from it', async () => {
      await moreRows.first().hover();
      await page.mouse.wheel(0, 3000);
      await expect(list.showSelectedButton).toBeVisible();
      await page.getByTestId('sort-menu-trigger').click();
      await page.getByRole('menuitem', {name: 'Headword'}).first().click();
      await expect(moreRows.first()).toContainText('qzmany00');
      await expect(list.showSelectedButton).toBeVisible();
    });

    await test.step('A new search starts at the top', async () => {
      await list.showSelectedButton.click();
      await expect(list.selectedEntry).toBeInViewport();
      await list.searchInput.fill('qzscrollwor');
      await expect.poll(() => list.getScrollTop()).toBe(0);
      await expect(list.showSelectedButton).toBeVisible();
      expect(await list.getScrollTop()).toBe(0);
    });
  });

  test('a failed load says so and can be tried again', async ({page}) => {
    const {list, label, button, moreRows} = parts(page);
    await list.searchInput.fill(DEFINITION_WORD);
    await expect(button).toContainText('2 more results');
    await failExtraFields(page, 'searchEntries');
    await button.click();

    await expect(label.getByRole('alert')).toHaveText("Couldn't load more results");
    await expect(label).toHaveAttribute('aria-busy', 'false');
    await expect(list.table.locator('[data-more-row]')).toHaveCount(0);

    await page.evaluate(() => (window as unknown as {extraFails: boolean}).extraFails = false);
    await label.getByRole('button', {name: 'Try again'}).click();
    await expect(moreRows).toHaveCount(2);
    await expect(label).toContainText('2 more results');
    await expect(label.getByRole('alert')).toHaveCount(0);

    await test.step('A failure for the next search does not leave the rows of the last one', async () => {
      await page.evaluate(() => (window as unknown as {extraFails: boolean}).extraFails = true);
      await list.searchInput.fill(TRANSLATION_WORD);
      await expect(label.getByRole('alert')).toBeVisible();
      await expect(moreRows).toHaveCount(0);
    });
  });

  test('a word result is not listed again among the extra results', async ({page}) => {
    const {list, button, moreRows} = parts(page);
    await createEntry(page, `${DEFINITION_WORD}self`, `also a ${DEFINITION_WORD}`);
    await list.searchInput.fill(DEFINITION_WORD);
    await expect(button).toContainText('2 more results');
    await button.click();
    await expect(moreRows).toHaveCount(2);
    await expect(moreRows.filter({hasText: `${DEFINITION_WORD}self`})).toHaveCount(0);
    await expect(list.entryRows.filter({hasText: `${DEFINITION_WORD}self`})).toHaveCount(1);
  });

  test('a late count of an earlier search does not replace the current one', async ({page}) => {
    const {list, button} = parts(page);
    await page.evaluate((slowQuery) => {
      const api = window.__PLAYWRIGHT_UTILS__.demoApi;
      const state = Object.assign(window as unknown as {slowCount: PromiseWithResolvers<void>, slowAnswered: Promise<number>}, {slowCount: Promise.withResolvers<void>()});
      const countEntries = api.countEntries.bind(api);
      api.countEntries = (query, options) => {
        if (!options?.searchFields || query !== slowQuery) return countEntries(query, options);
        return state.slowAnswered = state.slowCount.promise.then(() => countEntries(query, options));
      };
    }, DEFINITION_WORD);
    await list.searchInput.fill(DEFINITION_WORD);
    await page.waitForFunction(() => 'slowAnswered' in window);
    await list.searchInput.fill(TRANSLATION_WORD);
    await expect(button).toContainText('1 more result');

    await page.evaluate(async () => {
      const state = window as unknown as {slowCount: PromiseWithResolvers<void>, slowAnswered: Promise<number>};
      state.slowCount.resolve();
      await state.slowAnswered;
      await new Promise(requestAnimationFrame);
    });
    await expect(button).toContainText('1 more result');
  });

  test('when only the count fails, the button is offered without a number', async ({page}) => {
    const {list, button} = parts(page);
    await list.searchInput.fill(DEFINITION_WORD);
    await expect(button).toContainText('2 more results');
    await failExtraFields(page, 'countEntries');
    await list.searchInput.fill(TRANSLATION_WORD);
    await expect(button).toContainText('Search definitions, examples, notes and custom fields');
    await expect(button).not.toContainText('2 more results');
  });

  test('a slow answer shows a spinner and skeleton rows, then the rows', async ({page}) => {
    const {list, label, button, moreRows} = parts(page);
    await list.searchInput.fill(DEFINITION_WORD);
    await expect(button).toContainText('2 more results');

    await page.evaluate(() => {
      const api = window.__PLAYWRIGHT_UTILS__.demoApi;
      const gate = Promise.withResolvers<void>();
      (window as unknown as {releaseMore: () => void}).releaseMore = () => gate.resolve();
      const countEntries = api.countEntries.bind(api);
      api.countEntries = async (query, options) => {
        if (options?.searchFields) await gate.promise;
        return countEntries(query, options);
      };
    });
    await button.click();

    await expect(label).toHaveAttribute('aria-busy', 'true');
    // the count the button had stays, and as many skeleton rows stand in
    await expect(label).toContainText('2 more results');
    await expect(list.table.locator('[data-more-row] [data-skeleton]')).toHaveCount(2);
    await expect(list.table.getByRole('status')).toContainText(/No (entries|words) found/);

    await page.evaluate(() => (window as unknown as {releaseMore: () => void}).releaseMore());
    await expect(moreRows.filter({hasText: 'qzmoreone'})).toBeVisible();
    await expect(list.table.locator('[data-more-row] [data-skeleton]')).toHaveCount(0);
    await expect(label).toHaveAttribute('aria-busy', 'false');
  });
});
