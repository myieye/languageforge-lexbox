import {expect, test, type Page} from '@playwright/test';

/** Pretends that these languages are translated well enough, so the tests don't depend on the current translations. */
async function translated(page: Page, ...locales: string[]) {
  await page.route('**/@id/__x00__virtual:translated-locales*', (route) => route.fulfill({
    contentType: 'text/javascript',
    body: `export default ${JSON.stringify(Object.fromEntries(locales.map((locale) => [locale, 1])))}`,
  }));
}

async function open(page: Page) {
  // the language picker is in there
  await page.addInitScript(() => localStorage.setItem('fw-lite-sidebar-help-open', 'true'));
  await page.goto('/testing/project-view');
  await expect(page.getByRole('row').first()).toBeVisible();
}

function picker(page: Page, language: string) {
  return page.getByRole('button', {name: language, exact: true});
}

async function choose(page: Page, current: string, language: string) {
  await picker(page, current).click();
  await page.getByRole('menuitemradio', {name: language, exact: true}).click();
  await expect(page.getByRole('menuitemradio')).toHaveCount(0);
  await expect(picker(page, language)).toBeVisible();
}

test.describe('on a French device', () => {
  test.use({locale: 'fr-CA'});

  test('the app starts in French, and in nothing else first', async ({page}) => {
    await translated(page, 'fr');
    const loaded: string[] = [];
    page.on('request', (request) => {
      const catalog = /locales\/(\w+)\.po/.exec(request.url())?.[1];
      if (catalog) loaded.push(catalog);
    });
    await open(page);
    await expect(picker(page, 'Français')).toBeVisible();
    await expect(page.locator('html')).toHaveAttribute('lang', 'fr');
    expect(loaded).toEqual(['fr']);
    expect(await page.evaluate(() => localStorage.getItem('locale'))).toBeNull();
  });

  test('someone who goes back to English keeps it', async ({page}) => {
    await translated(page, 'fr');
    await open(page);
    await choose(page, 'Français', 'English');
    await open(page);
    await expect(picker(page, 'English')).toBeVisible();
  });

  test('the app stays English until French is translated well enough', async ({page}) => {
    await translated(page, 'es');
    await open(page);
    await expect(picker(page, 'English')).toBeVisible();
  });

  test('choosing English while the app is in English already counts as a choice', async ({page}) => {
    await translated(page);
    await open(page);
    await choose(page, 'English', 'English');
    await translated(page, 'fr');
    await open(page);
    await expect(picker(page, 'English')).toBeVisible();
  });
});

test.describe('on an English device', () => {
  test.use({locale: 'en-GB'});

  test('the app starts in English', async ({page}) => {
    await translated(page, 'es', 'fr');
    await open(page);
    await expect(picker(page, 'English')).toBeVisible();
  });
});
