import {expect, test, type Page} from '@playwright/test';

import {DemoProjectPage} from './demo-project.page';

test.describe('Picker opened before its options have loaded', () => {
  let projectPage: DemoProjectPage;

  test.beforeEach(async ({page}) => {
    projectPage = new DemoProjectPage(page);
    await projectPage.goto();
  });

  /** Before anything reads the (lazily loaded) domains */
  function holdDomains(page: Page, count: number) {
    return page.evaluate((count) => {
      const domains = Array.from({length: count}, (_, i) => ({
        id: `00000000-0000-4000-8000-${String(i).padStart(12, '0')}`,
        name: {en: `Domain ${String(i).padStart(3, '0')}`},
        code: `9.${String(i).padStart(3, '0')}`,
        abbreviation: {},
        description: {},
        predefined: true,
      }));
      window.__PLAYWRIGHT_UTILS__.demoApi.getSemanticDomains = () =>
        new Promise((resolve) => Object.assign(window, {releaseDomains: () => resolve(domains)}));
    }, count);
  }

  function releaseDomains(page: Page) {
    return page.evaluate(() => (window as unknown as {releaseDomains: () => void}).releaseDomains());
  }

  const pickers = [
    {
      name: 'multi-select',
      open: async (page: Page) => {
        await projectPage.entriesList.entryRows.filter({hasNotText: 'Add to dictionary'}).first().click();
        await page.locator('[data-field-id="semanticDomains"]').getByRole('combobox').click();
      },
    },
    {
      name: 'single-select',
      open: async (page: Page) => {
        await page.getByRole('button', {name: 'Toggle filters'}).click();
        await page.getByRole('combobox').filter({hasText: 'Any semantic domain'}).click();
      },
    },
  ];

  for (const {name, open} of pickers) {
    for (const count of [100, 3]) {
      for (const viewport of [{width: 1280, height: 720}, {width: 400, height: 800}]) {
        test(`${name} filters ${count} options by what was typed before they came, ${viewport.width} px wide`, async ({page}) => {
          await page.setViewportSize(viewport);
          await holdDomains(page, count);
          await open(page);
          await expect(page.getByRole('listbox')).toBeVisible();
          const filter = page.getByPlaceholder('Filter...');
          await expect(filter).toBeFocused();
          await page.keyboard.type('Domain 0');
          await releaseDomains(page);
          const options = page.getByRole('option', {name: /^9\./});
          await expect(options).toHaveCount(Math.min(count, 30));

          await page.keyboard.type('02');
          await expect(filter).toHaveValue('Domain 002');
          await expect(options.first()).toHaveAccessibleName('9.002 Domain 002');
          await expect(options.first()).toHaveAttribute('aria-selected', 'true');
          await page.keyboard.press('Enter');
          await page.keyboard.press('Escape');
          await expect(page.getByRole('combobox').filter({hasText: '9.002 Domain 002'}).first()).toBeVisible();
        });
      }
    }
  }

  test('focus returns to the picker on a phone after a short list came while it was open', async ({page}) => {
    await page.setViewportSize({width: 400, height: 800});
    await holdDomains(page, 3);
    await page.getByRole('button', {name: 'Toggle filters'}).click();
    await page.getByRole('combobox').filter({hasText: 'Any semantic domain'}).press('Enter');
    await expect(page.getByPlaceholder('Filter...')).toBeFocused();
    await releaseDomains(page);
    await expect(page.getByRole('option', {name: /^9\./})).toHaveCount(3);

    await page.keyboard.press('ArrowDown');
    await page.keyboard.press('Enter');

    await expect(page.getByRole('listbox')).toHaveCount(0);
    await expect(page.getByRole('combobox').filter({hasText: /^\s*9\./})).toBeFocused();
  });

  test('a short list has no filter box if it is there when the picker opens', async ({page}) => {
    await holdDomains(page, 3);
    await pickers[1].open(page);
    await releaseDomains(page);
    await expect(page.getByRole('option', {name: /^9\./})).toHaveCount(3);
    await expect(page.getByPlaceholder('Filter...')).toBeVisible();
    await page.keyboard.press('Escape');
    await expect(page.getByRole('listbox')).toHaveCount(0);

    await page.getByRole('combobox').filter({hasText: 'Any semantic domain'}).click();
    await expect(page.getByRole('option', {name: /^9\./})).toHaveCount(3);
    await expect(page.getByPlaceholder('Filter...')).toHaveCount(0);
  });

  test('opening a word loads no semantic domains before their picker is opened', async ({page}) => {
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
    const field = page.locator('[data-field-id="semanticDomains"]').getByRole('combobox');
    await expect(field).toBeVisible();
    await page.waitForTimeout(500);
    expect(await loads()).toBe(0);

    await field.click();
    await expect(page.getByRole('option').first()).toBeVisible();
    expect(await loads()).toBe(1);
  });
});
