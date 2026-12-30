import {expect, test} from '@playwright/test';
import {docsScreenshot} from './docs-screenshot';

// docs/site/fw-lite/review-words.md

test.use({viewport: {width: 1000, height: 520}});

test('a word that changed since it was reviewed', async ({page}) => {
  await page.goto('/testing/project-view');
  await expect(page.locator('[role="table"]')).toBeVisible({timeout: 10_000});
  await page.getByRole('textbox', {name: 'Filter'}).fill('ambuk');
  const rows = page.getByRole('row').filter({hasText: 'ambuk'});
  await expect(rows.first()).toBeVisible();
  await page.evaluate(async () => {
    const {demoApi, setHistoryService} = window.__PLAYWRIGHT_UTILS__;
    setHistoryService(demoApi.reviews.history);
    const words = await demoApi.searchEntries('ambuk');
    demoApi.receiveMarks(words.slice(0, 3).map(word => word.id), 'Alma', new Date('2026-05-04T12:00:00'));
    demoApi.receiveChange(words[0].id, word => word.note = {en: {spans: [{text: 'also of animals', ws: 'en'}]}}, 'Ben', new Date('2026-06-02T09:30:00'));
  });
  await rows.first().click();
  await page.getByRole('button', {name: 'What changed'}).click();
  await expect(page.getByTestId('changes-since')).toContainText('Ben');
  await expect(page.getByRole('button', {name: 'Mark reviewed'})).toHaveAttribute('aria-disabled', 'false');
  await page.evaluate(() => (document.activeElement as HTMLElement).blur());
  await page.mouse.move(0, 0);
  await docsScreenshot(page, 'word-changed-since');
});
