import {expect, test} from '@playwright/test';
import {DemoProjectPage} from './demo-project.page';

test('the page tells the browser which language the app is in', async ({page}) => {
  const projectPage = new DemoProjectPage(page);
  await projectPage.goto();
  await expect(page.locator('html')).toHaveAttribute('lang', 'en');
  for (const lang of ['es', 'fr', 'id', 'ko', 'ms', 'sw', 'vi']) {
    await page.evaluate((locale) => localStorage.setItem('locale', locale), lang);
    await page.reload();
    await expect(page.locator('html')).toHaveAttribute('lang', lang);
  }
});

test('dictionary text keeps its own language when the app is in another one', async ({page}) => {
  const projectPage = new DemoProjectPage(page);
  await projectPage.goto();
  await page.evaluate(() => localStorage.setItem('locale', 'fr'));
  await page.reload();
  await expect(page.locator('html')).toHaveAttribute('lang', 'fr');
  const row = projectPage.entriesList.entryRows.filter({hasText: 'a building for dwelling'}).first();
  await expect(row.locator('[lang="en"]')).toHaveText('a building for dwelling');
  await expect(row.locator('[lang="seh"]')).toContainText('nyumba');
  await row.click();

  await expect(page.locator('[data-field-id="gloss"] [lang="en"]').first()).toHaveValue('house');
  await expect(page.locator('[data-field-id="definition"] [lang="en"]').first()).toHaveText('a building for dwelling');
  // the dictionary preview
  await expect(page.locator('strong [lang="seh"]').first()).toContainText('nyumba');
  await expect(page.locator('span[lang="en"]', {hasText: 'a building for dwelling'})).toBeVisible();
  await expect(page.locator('span[lang="en"]', {hasText: 'My house is big'})).toBeVisible();
});

test('grey text in the word list is dark enough in every theme', async ({page}) => {
  const projectPage = new DemoProjectPage(page);
  await projectPage.goto();
  await projectPage.entriesList.entryRows.first().click();
  await expect(projectPage.entriesList.selectedEntry).toBeVisible();
  await page.addStyleTag({content: '* { transition: none !important; }'});
  await page.mouse.move(0, 0);

  const contrasts = await page.evaluate(() => {
    const context = document.createElement('canvas').getContext('2d', {willReadFrequently: true})!;
    /** The color of the last layer, painted over those before it. */
    function paint(layers: string[]) {
      context.clearRect(0, 0, 1, 1);
      for (const layer of layers) {
        context.fillStyle = layer;
        context.fillRect(0, 0, 1, 1);
      }
      return [...context.getImageData(0, 0, 1, 1).data].slice(0, 3);
    }
    function luminance(rgb: number[]) {
      const [r, g, b] = rgb.map((c) => c / 255).map((c) => (c <= 0.04045 ? c / 12.92 : ((c + 0.055) / 1.055) ** 2.4));
      return 0.2126 * r + 0.7152 * g + 0.0722 * b;
    }
    function contrast(element: Element) {
      const backgrounds: string[] = [];
      for (let e: Element | null = element; e; e = e.parentElement) backgrounds.unshift(getComputedStyle(e).backgroundColor);
      const [dark, light] = [luminance(paint(backgrounds)), luminance(paint([...backgrounds, getComputedStyle(element).color]))]
        .sort((a, b) => a - b);
      return (light + 0.05) / (dark + 0.05); // not rounded: 4.496 is too pale
    }
    const texts = {
      row: '[role="row"][aria-selected="false"] .text-muted-foreground',
      selectedRow: '[role="row"][aria-selected="true"] .text-muted-foreground',
      searchHint: 'input.real-input + label',
    };
    return ['light', 'dark'].flatMap((mode) => ['blue', 'green', 'rose', 'orange', 'violet', 'stone'].flatMap((theme) => {
      document.documentElement.classList.toggle('dark', mode === 'dark');
      document.documentElement.setAttribute('data-theme', theme);
      return Object.entries(texts).map(([name, selector]) => ({mode, theme, name, contrast: contrast(document.querySelector(selector)!)}));
    }));
  });

  expect(contrasts).toHaveLength(36);
  // WCAG 2.2, 1.4.3
  expect(contrasts.filter((c) => c.contrast < 4.5)).toEqual([]);
});
