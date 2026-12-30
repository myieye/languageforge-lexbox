import {expect, test, type Page} from '@playwright/test';

import {DemoProjectPage} from './demo-project.page';

const NAMES = ['Sky', 'Sun', 'Person', 'Food', 'Fruit', 'Fresh water', 'Work'];

for (const count of [NAMES.length, 100]) {
  test.describe(`Typing on a picker with ${count} options`, () => {
    let projectPage: DemoProjectPage;

    test.beforeEach(async ({page}) => {
      projectPage = new DemoProjectPage(page);
      await projectPage.goto();
      // Before anything reads the (lazily loaded) domains
      await page.evaluate(({names, count}) => {
        const all = [...names, ...Array.from({length: count - names.length}, (_, i) => `Domain ${i}`)];
        window.__PLAYWRIGHT_UTILS__.demoApi.getSemanticDomains = () => Promise.resolve(all.map((name, i) => ({
          id: `00000000-0000-4000-8000-${String(i).padStart(12, '0')}`,
          name: {en: name}, code: `9.${i}`, abbreviation: {}, description: {}, predefined: true,
        })));
      }, {names: NAMES, count});
    });

    function filter(page: Page) {
      return page.getByPlaceholder('Filter...');
    }
    function options(page: Page) {
      return page.getByRole('option');
    }

    async function multiSelect(page: Page) {
      await projectPage.entriesList.entryRows.filter({hasNotText: 'Add to dictionary'}).first().click();
      return page.locator('[data-field-id="semanticDomains"]').getByRole('combobox');
    }

    async function singleSelect(page: Page) {
      await page.getByRole('button', {name: 'Toggle filters'}).click();
      return page.getByRole('combobox').filter({hasText: /Any semantic domain|9\./});
    }

    test('picks from a closed multi-select, and goes on in the same list', async ({page}) => {
      const picker = await multiSelect(page);
      await picker.focus();
      await page.keyboard.type('fru');
      await expect(filter(page)).toHaveValue('fru');
      await expect(filter(page)).toBeFocused();
      await expect(options(page).first()).toHaveAccessibleName(/Fruit/);
      await page.keyboard.press('Enter');
      await filter(page).fill('');
      // Space is text now, not a pick
      await page.keyboard.type('fresh w');
      await expect(options(page).first()).toHaveAccessibleName(/Fresh water/);
      await page.keyboard.press('Enter');
      await page.keyboard.press('Escape');
      await expect(picker).toBeFocused();
      await expect(picker).toContainText('Fruit');
      await expect(picker).toContainText('Fresh water');
    });

    test('picks from a closed single select', async ({page}) => {
      const picker = await singleSelect(page);
      await picker.focus();
      await page.keyboard.type('work');
      await expect(filter(page)).toHaveValue('work');
      await expect(options(page).first()).toHaveAccessibleName(/Work/);
      await page.keyboard.press('Enter');
      await expect(page.getByRole('listbox')).toHaveCount(0);
      await expect(picker).toContainText('Work');
      await expect(picker).toBeFocused();

      // the value that was picked is not among these, and must not take the highlight with it
      await page.keyboard.type('s');
      await expect(options(page).first()).toHaveAccessibleName(/Sky|Sun/);
      await page.waitForTimeout(200);
      await page.keyboard.press('Enter');
      await expect(picker).toContainText(/Sky|Sun/);
    });

    test('filters a list that is already open, and starts without a filter the next time', async ({page}) => {
      const picker = await multiSelect(page);
      await picker.press('Enter');
      await expect(page.getByRole('listbox')).toBeVisible();
      await page.keyboard.type('sun');
      await expect(filter(page)).toHaveValue('sun');
      await expect(options(page).first()).toHaveAccessibleName(/Sun/);
      await page.keyboard.press('Escape');
      await expect(page.getByRole('listbox')).toHaveCount(0);

      await picker.press('Enter');
      await expect(options(page).first()).toBeVisible();
      if (count < 10) await expect(filter(page)).toHaveCount(0);
      else await expect(filter(page)).toHaveValue('');
    });

    test('Space opens a closed picker without a filter', async ({page}) => {
      const picker = await multiSelect(page);
      // A list that opens before its options are there keeps the filter box, so load them first
      await picker.press('Enter');
      await expect(options(page).first()).toBeVisible();
      await page.keyboard.press('Escape');
      await expect(page.getByRole('listbox')).toHaveCount(0);

      await picker.focus();
      await page.keyboard.press('Space');
      await expect(options(page).first()).toBeVisible();
      if (count < 10) await expect(filter(page)).toHaveCount(0);
      else await expect(filter(page)).toHaveValue('');
    });

    test('types letters made with AltGr, and leaves shortcuts alone', async ({page}) => {
      const picker = await multiSelect(page);
      await picker.focus();
      await picker.evaluate(el => {
        const init = {bubbles: true, cancelable: true, ctrlKey: true, altKey: true};
        el.dispatchEvent(new KeyboardEvent('keydown', {...init, key: 'x', altKey: false}));
        el.dispatchEvent(new KeyboardEvent('keydown', {...init, key: 'y'}));
      });
      await expect(picker).toHaveAttribute('aria-expanded', 'false');
      await picker.evaluate(el => el.dispatchEvent(new KeyboardEvent('keydown',
        {bubbles: true, cancelable: true, ctrlKey: true, altKey: true, modifierAltGraph: true, key: 'ŋ'})));
      await expect(filter(page)).toHaveValue('ŋ');
    });
  });
}
