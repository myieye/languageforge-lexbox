import {expect, test, type Page} from '@playwright/test';
import {DemoProjectPage} from './demo-project.page';

// Android's web view enlarges every text by the phone's font size, but no box. On an emulated phone, Chromium does the
// same for text-size-adjust. The largest font size on most phones is 200%.
test.skip(({browserName}) => browserName !== 'chromium', 'Only Chromium can imitate the text size of a phone');
test.use({isMobile: true, hasTouch: true, viewport: {width: 360, height: 640}});

async function enlargeText(page: Page) {
  await page.addInitScript(() => addEventListener('DOMContentLoaded', () => {
    const style = document.createElement('style');
    style.textContent = 'html { text-size-adjust: 200% !important; }';
    document.documentElement.append(style);
  }));
}

/** Texts that stick out of the screen or of their card or button, or that run into what is below their label */
async function cutOffTexts(page: Page): Promise<string[]> {
  return page.evaluate(() => {
    const texts = document.createTreeWalker(document.body, NodeFilter.SHOW_TEXT);
    const found: string[] = [];
    while (texts.nextNode()) {
      const element = texts.currentNode.parentElement!;
      const text = texts.currentNode.textContent!.trim();
      if (!text || element.closest('.sr-only') || !element.checkVisibility({visibilityProperty: true})) continue;
      const range = document.createRange();
      range.selectNodeContents(texts.currentNode);
      const {left, right, width, height, top, bottom} = range.getBoundingClientRect();
      if (!width || bottom < 0 || top > innerHeight) continue;
      let shortened = false;
      for (let e: Element | null = element; e; e = e.parentElement) shortened ||= getComputedStyle(e).textOverflow === 'ellipsis';
      if (shortened) continue;
      const box = element.closest('button, [data-slot="card"]')?.getBoundingClientRect() ?? {left: 0, right: innerWidth};
      const label = element.closest('label')?.getBoundingClientRect();
      if (right > Math.min(innerWidth, box.right) + 1 || left < Math.max(0, box.left) - 1 || (label && height > label.height + 10)) found.push(text);
    }
    return found;
  });
}

test('nothing is cut off on a small phone with the largest text', async ({page}) => {
  await enlargeText(page);
  const project = new DemoProjectPage(page);
  await project.goto();
  const text = await page.getByRole('button', {name: 'Headword'}).evaluate(button => getComputedStyle(button).fontSize);
  expect(text).toBe('24px');
  expect(await cutOffTexts(page)).toEqual([]);

  await page.getByRole('button', {name: 'Toggle filters'}).tap();
  await expect(page.getByText('Match diacritics exactly')).toBeInViewport({ratio: 1});
  expect(await cutOffTexts(page)).toEqual([]);
  await page.keyboard.press('Escape');

  await project.entriesList.entryRows.first().tap();
  await page.locator('button:has(.i-mdi-dots-vertical)').first().tap();
  await expect(page.getByText('Open in new window', {exact: false})).toBeInViewport({ratio: 1});
  expect(await cutOffTexts(page)).toEqual([]);
});

test('nothing is cut off with the largest text in long semantic domains and in the picker', async ({page}) => {
  await enlargeText(page);
  const project = new DemoProjectPage(page);
  await project.goto();
  const {id: entryId} = await project.api.createEntryWithForms({seh: '0000'});
  await page.evaluate(async (entryId) => {
    await window.__PLAYWRIGHT_UTILS__.demoApi.createSense(entryId, {id: crypto.randomUUID(), entryId, gloss: {en: 'hen'}, definition: {}, exampleSentences: [], pictures: [], semanticDomains: [
      {id: crypto.randomUUID(), code: '6.3.1', name: {en: 'Domesticated animal kept for its eggs or meat'}, abbreviation: {}, description: {}, predefined: true},
    ]});
  }, entryId);
  await project.entriesList.entryRows.filter({hasText: '0000'}).tap();
  const domain = page.locator('[data-field-id="semanticDomains"]').getByText('Domesticated animal');
  await domain.scrollIntoViewIfNeeded();
  expect(await cutOffTexts(page)).toEqual([]);

  await page.getByRole('button', {name: 'Part of', exact: true}).first().tap();
  await expect(page.getByRole('dialog').getByRole('button', {name: 'Select Word'})).toBeInViewport({ratio: 1});
  expect(await cutOffTexts(page)).toEqual([]);
});

test('the title of an open word keeps room beside its buttons with the largest text', async ({page}) => {
  await page.setViewportSize({width: 320, height: 640});
  await enlargeText(page);
  const project = new DemoProjectPage(page);
  await project.goto();
  // One more thing beside the title
  await page.evaluate(() => window.__PLAYWRIGHT_UTILS__.setWrite(false));
  await project.api.createEntryWithForms({seh: '0mbuka'});
  await project.entriesList.entryRows.filter({hasText: '0mbuka'}).tap();

  await expect(page.getByRole('button', {name: 'Read-only'})).toBeInViewport({ratio: 1});
  await expect(page.locator('button:has(.i-mdi-dots-vertical)').filter({visible: true}).first()).toBeInViewport({ratio: 1});
  const title = page.locator('header h2', {hasText: '0mbuka'});
  await expect(title).toBeInViewport({ratio: 1});
  expect(await title.evaluate(element => element.scrollWidth - element.clientWidth)).toBeLessThanOrEqual(0);
});

test('"Show selected" fits beside an open word on a tablet with the largest text', async ({page}) => {
  await page.setViewportSize({width: 768, height: 1024});
  await enlargeText(page);
  const project = new DemoProjectPage(page);
  await project.goto();
  await project.entriesList.entryRows.nth(1).tap();
  await expect(page.locator('[data-field-id="lexemeForm"]').first()).toBeVisible();
  await project.entriesList.vlist.evaluate(list => list.scrollTop = 4000);

  const button = page.getByRole('button', {name: 'Show selected'});
  await expect(button).toBeInViewport({ratio: 1});
  expect(await cutOffTexts(page)).toEqual([]);
});

for (const view of ['dashboard', 'tasks', 'activity']) {
  test(`nothing is cut off with the largest text: ${view}`, async ({page}) => {
    await enlargeText(page);
    await page.goto(`/testing/project-view/${view}`);
    await expect(page.locator('[data-sidebar="trigger"]').first()).toBeVisible({timeout: 15_000});
    if (view === 'dashboard') await expect(page.getByTestId('total-entries')).toBeVisible();
    expect(await cutOffTexts(page)).toEqual([]);
  });
}
