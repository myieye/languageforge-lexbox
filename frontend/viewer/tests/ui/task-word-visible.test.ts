import {expect, test} from '@playwright/test';
import {DemoProjectPage} from './demo-project.page';

for (const keyboard of ['makes the page smaller', 'covers the page']) test(`the word, the question and the field stay visible when the keyboard of a phone ${keyboard}`, async ({page}) => {
  const projectPage = new DemoProjectPage(page);
  await projectPage.goto();
  const {entryId, headword} = await projectPage.api.getEntryWithEnglishGloss();
  await page.evaluate(async (id) => {
    const {demoApi} = window.__PLAYWRIGHT_UTILS__;
    const entry = structuredClone(await demoApi.getEntry(id))!;
    await demoApi.updateEntry(entry, {
      ...entry,
      senses: Array.from({length: 8}, (_, i) => ({
        ...entry.senses[0], id: crypto.randomUUID(), definition: {}, exampleSentences: [], pictures: [], gloss: {en: `meaning ${i}`},
      })),
    });
  }, entryId);
  await page.getByRole('button', {name: 'Tasks'}).first().click();
  await page.locator('[data-field-key]').filter({hasText: 'Definition'}).first().click();
  await page.locator('[data-task-id="sense-no-definition-en"]').click();
  await page.setViewportSize({width: 390, height: 780});
  await projectPage.entriesList.entryRows.filter({hasText: headword}).first().click();

  const popup = page.getByRole('dialog');
  const field = popup.getByRole('textbox', {name: 'Eng'});
  await expect(field).toBeFocused();
  if (keyboard === 'makes the page smaller') await page.setViewportSize({width: 390, height: 400});
  else await page.evaluate(() => {
    Object.defineProperty(window.visualViewport, 'height', {value: 400});
    window.visualViewport!.dispatchEvent(new Event('resize'));
  });
  await field.pressSequentially('typed');
  await field.evaluate((el) => el.scrollIntoView({block: 'nearest'})); // as phones do when the keyboard opens

  await expect(popup.locator('strong').first()).toBeInViewport({ratio: 1});
  await expect(popup.getByText('Type a Definition')).toBeInViewport({ratio: 1});
  await expect(field).toBeInViewport({ratio: 0.99}); // scrolling rounds to less than a pixel
  await expect(popup.getByRole('button', {name: 'Next'})).toBeInViewport({ratio: 1});
  if (keyboard === 'covers the page') {
    // Above the keyboard, or as near to its top as the drawer puts itself
    const {y} = (await popup.boundingBox())!;
    const {y: fieldY, height} = (await field.boundingBox())!;
    expect(fieldY + height - y).toBeLessThan(400);
  }
  // Nothing lies over the word
  const covered = await popup.locator('strong').first().evaluate((el) => {
    const {left, top, height} = el.getBoundingClientRect();
    return !el.contains(document.elementFromPoint(left + 5, top + height / 2));
  });
  expect(covered).toBe(false);
});
