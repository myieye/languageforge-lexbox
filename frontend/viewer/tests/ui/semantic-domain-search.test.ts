import {expect, test, type Page} from '@playwright/test';

import {DemoProjectPage} from './demo-project.page';

// Real ids, because the example words are looked up by id
const DOMAINS = [
  ['1.1', 'Sky', '999581c4-1611-4acb-ae1b-5e6c1dfe6f0c'],
  ['4.2.3.3', 'Sing', 'de6b15d3-6409-4998-b03d-903133f4ad70'],
  ['4.7.3', 'Break the law', '1dc717b9-c5e8-4482-b076-22102da9d553'],
  ['9.9', 'Chairs or irons', '00000000-0000-4000-8000-000000000999'],
  ['9.91', 'Church of iron', '00000000-0000-4000-8000-000000000991'],
];
const FILLER = Array.from({length: 40}, (_, i) => [`9.${i}`, `Thing ${i}`, `00000000-0000-4000-8000-${String(i).padStart(12, '0')}`]);

test.describe('Semantic domain search', () => {
  let projectPage: DemoProjectPage;

  test.beforeEach(async ({page}) => {
    projectPage = new DemoProjectPage(page);
    await projectPage.goto();
    // Before anything reads the (lazily loaded) domains
    await page.evaluate((domains) => {
      window.__PLAYWRIGHT_UTILS__.demoApi.getSemanticDomains = () => Promise.resolve(domains.map(([code, name, id]) => ({
        id, code, name: {en: name}, abbreviation: {}, description: {}, predefined: true,
      })));
    }, [...DOMAINS, ...FILLER]);
  });

  function filter(page: Page, text: string) {
    return page.getByPlaceholder('Filter...').fill(text);
  }

  test('the editor finds a domain by an example word and shows the word', async ({page}) => {
    await projectPage.entriesList.entryRows.filter({hasNotText: 'Add to dictionary'}).first().click();
    const field = page.locator('[data-field-id="semanticDomains"]').getByRole('combobox');
    await field.click();
    await filter(page, 'choir');
    const option = page.getByRole('option', {name: /^4\.2\.3\.3 Sing, choir/});
    await expect(option).toContainText('choir');
    await option.click();
    await page.keyboard.press('Escape');
    await expect(field).toContainText('4.2.3.3 Sing');
    await expect(field).not.toContainText('choir');
  });

  test('the filter puts true matches for "sin" before "Sing"', async ({page}) => {
    await page.getByRole('button', {name: 'Toggle filters'}).click();
    await page.getByRole('combobox').filter({hasText: 'Any semantic domain'}).click();
    await filter(page, 'sin');
    const options = page.getByRole('option');
    await expect(options.nth(0)).toHaveAccessibleName(/^4\.7\.3 Break the law, .*sin/);
    await expect(options.nth(1)).toHaveAccessibleName('4.2.3.3 Sing');
    await expect(options.nth(0)).toContainText(/Break the law\s.*sin/);
    await options.nth(0).click();
    await expect(page.getByRole('combobox').filter({hasText: '4.7.3 Break the law'})).toBeVisible();
  });

  for (const picker of ['editor', 'filter'] as const) {
    // Opens the picker with the example words held back
    async function openBeforeExampleWords(page: Page): Promise<() => void> {
      let release = () => {};
      const released = new Promise<void>((resolve) => (release = resolve));
      await page.route(/example-words\.en/, async (route) => {
        await released;
        await route.continue();
      });
      if (picker === 'editor') await projectPage.entriesList.entryRows.filter({hasNotText: 'Add to dictionary'}).first().click();
      else await page.getByRole('button', {name: 'Toggle filters'}).click();
      const field = picker === 'editor'
        ? page.locator('[data-field-id="semanticDomains"]').getByRole('combobox')
        : page.getByRole('combobox').filter({hasText: 'Any semantic domain'});
      await field.click();
      return release;
    }

    test(`Enter in the ${picker} picks the best match when the example words arrive late`, async ({page}) => {
      const release = await openBeforeExampleWords(page);
      await filter(page, 'choir');
      const highlighted = page.locator('[role="option"][aria-selected="true"]');
      await expect(highlighted).toHaveAccessibleName('9.9 Chairs or irons');
      release();
      await expect(highlighted).toHaveAccessibleName(/^4\.2\.3\.3 Sing, choir/);
      await page.keyboard.press('Enter');
      await page.keyboard.press('Escape');
      await expect(page.getByRole('combobox').filter({hasText: '4.2.3.3 Sing'})).toBeVisible();
    });

    test(`Enter in the ${picker} picks what the arrow keys highlighted before the example words arrived`, async ({page}) => {
      const release = await openBeforeExampleWords(page);
      await filter(page, 'choir');
      const options = page.getByRole('option');
      await expect(options.first()).toHaveAttribute('aria-selected', 'true');
      await page.keyboard.press('ArrowDown');
      const highlighted = page.locator('[role="option"][aria-selected="true"]');
      await expect(highlighted).toHaveAccessibleName('9.91 Church of iron');
      release();
      await expect(options.first()).toHaveAccessibleName(/^4\.2\.3\.3 Sing, choir/);
      await expect(highlighted).toHaveAccessibleName('9.91 Church of iron');
      await page.keyboard.press('Enter');
      await page.keyboard.press('Escape');
      await expect(page.getByRole('combobox').filter({hasText: '9.91 Church of iron'})).toBeVisible();
    });
  }
});
