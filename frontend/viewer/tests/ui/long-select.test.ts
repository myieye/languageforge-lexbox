import {expect, test, type Page} from '@playwright/test';

import {DemoProjectPage} from './demo-project.page';

// Long selects render 30 options and load 30 more as the list scrolls down.
test.describe('Long select paging', () => {
  let projectPage: DemoProjectPage;

  test.beforeEach(async ({page}) => {
    projectPage = new DemoProjectPage(page);
    await projectPage.goto();
    // Before anything reads the (lazily loaded) domains
    await page.evaluate(() => {
      const api = window.__PLAYWRIGHT_UTILS__.demoApi;
      api.getSemanticDomains = () => Promise.resolve(Array.from({length: 100}, (_, i) => ({
        id: `00000000-0000-4000-8000-${String(i).padStart(12, '0')}`,
        name: {en: `Domain ${String(i).padStart(3, '0')}`},
        code: `9.${String(i).padStart(3, '0')}`,
        abbreviation: {},
        description: {},
        predefined: true,
      })));
    });
  });

  function scrollListToBottom(page: Page) {
    return page.getByRole('listbox').evaluate((el) => (el.scrollTop = el.scrollHeight));
  }

  test('multi-select loads more options as it scrolls', async ({page}) => {
    await projectPage.entriesList.entryRows.filter({hasNotText: 'Add to dictionary'}).first().click();
    await page.locator('[data-field-id="semanticDomains"]').getByRole('combobox').click();
    const options = page.getByRole('option');
    await expect(options).toHaveCount(30);
    // A highlighted option that scrolls out of view mustn't pull the list back when the next page loads
    await page.keyboard.press('ArrowDown');
    await expect(options.nth(1)).toHaveAttribute('aria-selected', 'true');

    await scrollListToBottom(page);
    await expect(options).toHaveCount(60);
    // Loading a page doesn't scroll the list back to the top
    await expect(options.nth(29)).toBeInViewport();
    await scrollListToBottom(page);
    await expect(options).toHaveCount(90);
    await expect(options.nth(59)).toBeInViewport();

    await page.getByPlaceholder('Filter...').fill('Domain 0');
    await expect(options).toHaveCount(30);

    // Loading a page keeps the highlight where the arrow keys left it
    for (const pageEnd of [29, 59]) {
      for (let i = 0; i < 29; i++) await page.keyboard.press('ArrowDown');
      await expect(options).toHaveCount(pageEnd + 31);
      await expect(options.nth(pageEnd)).toHaveAttribute('aria-selected', 'true');
      await page.keyboard.press('ArrowDown');
      await expect(options.nth(pageEnd + 1)).toHaveAttribute('aria-selected', 'true');
      await expect(options.nth(pageEnd + 1)).toBeInViewport();
    }

    // Reopening starts on the first option, not on one from a page that isn't rendered yet
    await page.keyboard.press('Escape');
    await expect(options).toHaveCount(0);
    await page.locator('[data-field-id="semanticDomains"]').getByRole('combobox').click();
    await expect(options).toHaveCount(30);
    await expect(options.first()).toHaveAttribute('aria-selected', 'true');
  });

  for (const picker of ['editor', 'filter'] as const) {
    test(`the filter box of the ${picker} tells screen readers which option is highlighted`, async ({page}) => {
      if (picker === 'editor') {
        await projectPage.entriesList.entryRows.filter({hasNotText: 'Add to dictionary'}).first().click();
        await page.locator('[data-field-id="semanticDomains"]').getByRole('combobox').click();
      } else {
        await page.getByRole('button', {name: 'Toggle filters'}).click();
        await page.getByRole('combobox').filter({hasText: 'Any semantic domain'}).click();
      }
      const input = page.getByPlaceholder('Filter...');
      await input.fill('Domain 04');
      const highlighted = page.locator('[role="option"][aria-selected="true"]');
      for (const name of ['9.040 Domain 040', '9.041 Domain 041']) {
        await expect(highlighted).toHaveAccessibleName(name);
        await expect(input).toHaveAttribute('aria-activedescendant', (await highlighted.getAttribute('id'))!);
        await page.keyboard.press('ArrowDown');
      }
      await expect(input).toHaveAttribute('aria-controls', (await page.getByRole('listbox').getAttribute('id'))!);
    });
  }

  // The time between two frames, stretched so that key presses reliably land in it
  function holdFrames(page: Page) {
    return page.evaluate(() => {
      const requestFrame = window.requestAnimationFrame.bind(window);
      const held: FrameRequestCallback[] = [];
      window.requestAnimationFrame = (callback) => held.push(callback);
      Object.assign(window, {
        releaseFrames: () => {
          window.requestAnimationFrame = requestFrame;
          for (const callback of held) requestFrame(callback);
          return new Promise((resolve) => requestFrame(resolve));
        },
      });
    });
  }

  function releaseFrames(page: Page) {
    return page.evaluate(() => (window as unknown as {releaseFrames: () => Promise<unknown>}).releaseFrames());
  }

  async function openSemanticDomains(page: Page) {
    await projectPage.entriesList.entryRows.filter({hasNotText: 'Add to dictionary'}).first().click();
    await page.locator('[data-field-id="semanticDomains"]').getByRole('combobox').click();
    const options = page.getByRole('option');
    await expect(options).toHaveCount(30);
    await expect(options.first()).toHaveAttribute('aria-selected', 'true');
    return options;
  }

  test('an option reached with the arrow keys while a page loads stays in view', async ({page}) => {
    const options = await openSemanticDomains(page);
    await holdFrames(page);
    for (let i = 0; i < 29; i++) await page.keyboard.press('ArrowDown');
    await expect(options).toHaveCount(60);
    // far enough that it's out of view from wherever the page began to load
    for (let i = 0; i < 10; i++) await page.keyboard.press('ArrowDown');
    await releaseFrames(page);
    await expect(options.nth(39)).toHaveAttribute('aria-selected', 'true');
    await expect(options.nth(39)).toBeInViewport();
  });

  test('an arrow key pressed on the first option while a page loads still moves the highlight', async ({page}) => {
    const options = await openSemanticDomains(page);
    await holdFrames(page);
    await scrollListToBottom(page);
    await expect(options).toHaveCount(60);
    await page.keyboard.press('ArrowDown');
    await releaseFrames(page);
    await expect(options.nth(1)).toHaveAttribute('aria-selected', 'true');
    await expect(options.nth(1)).toBeInViewport();
  });

  for (const [key, reached, loaded] of [['Home', 0, 60], ['End', 59, 90]] as const) {
    test(`${key} pressed while a page loads moves the highlight there`, async ({page}) => {
      const options = await openSemanticDomains(page);
      await page.keyboard.press('ArrowDown');
      await holdFrames(page);
      await scrollListToBottom(page);
      await expect(options).toHaveCount(60);
      await expect(options.nth(1)).toHaveAttribute('aria-selected', 'true');
      await page.keyboard.press(key);
      await releaseFrames(page);
      await expect(options).toHaveCount(loaded);
      await expect(options.nth(reached)).toHaveAttribute('aria-selected', 'true');
    });
  }

  test('single-select opens around a deep value and loads more below it', async ({page}) => {
    await page.getByRole('button', {name: 'Toggle filters'}).click();
    await page.getByRole('combobox').filter({hasText: 'Any semantic domain'}).click();
    await page.getByPlaceholder('Filter...').fill('Domain 040');
    await page.getByRole('option', {name: '9.040 Domain 040'}).click();

    await page.getByRole('combobox').filter({hasText: '9.040 Domain 040'}).click();
    const domains = page.getByRole('option', {name: /^9\./});
    // 20 above the value, the value, 30 below
    await expect(domains.first()).toHaveAccessibleName('9.020 Domain 020');
    await expect(page.getByRole('option', {name: '9.040 Domain 040'})).toBeInViewport();
    await expect(domains.last()).toHaveAccessibleName('9.070 Domain 070');

    await scrollListToBottom(page);
    await expect(domains.last()).toHaveAccessibleName('9.099 Domain 099');
    await expect(page.getByRole('option', {name: '9.070 Domain 070'})).toBeInViewport();

    await page.getByPlaceholder('Filter...').fill('Domain');
    await expect(domains).toHaveCount(30);
  });
});
