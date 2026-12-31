import {expect, test, type Page} from '@playwright/test';
import {DemoProjectPage} from './demo-project.page';

const phone = {width: 390, height: 800};
const phoneWithKeyboard = {width: 390, height: 460};

/** What is typed before the page has become smaller scrolls nothing, and only the next letter would */
async function openKeyboard(page: Page) {
  await page.setViewportSize(phoneWithKeyboard);
  await page.waitForFunction((height) => window.innerHeight === height, phoneWithKeyboard.height);
}

test.describe('The add button on a phone', () => {
  test.use({viewport: phone, hasTouch: true});

  test('does not cover the field that someone types in', async ({page}) => {
    const projectPage = new DemoProjectPage(page);
    await projectPage.goto();
    await page.locator('[role="grid"] [role="row"]').first().tap();

    for (const fieldId of ['gloss', 'definition']) {
      const field = page.locator(`[data-field-id="${fieldId}"]`).first().locator('input, [contenteditable="true"]').last();
      await page.setViewportSize(phone);
      await field.evaluate((element) => element.scrollIntoView({block: 'center'}));
      await field.tap();
      await expect(field).toBeFocused();
      await openKeyboard(page);
      await page.keyboard.type('abc');
      await expect(field).toBeInViewport({ratio: 1});

      const addButton = page.getByRole('button', {name: 'Add meaning', exact: true});
      const bottomOfField = await field.evaluate((element) => element.getBoundingClientRect().bottom);
      expect(bottomOfField).toBeLessThanOrEqual((await addButton.boundingBox())!.y);
    }
  });

  // Where the end of the space above the keyboard comes in the middle of the field, or above it
  for (const top of [428, 470]) test(`the keyboard leaves no field cut off that was ${top} px from the top`, async ({page}) => {
    const projectPage = new DemoProjectPage(page);
    await projectPage.goto();
    await page.locator('[role="grid"] [role="row"]').first().tap();
    for (const fieldId of ['gloss', 'definition']) {
      const field = page.locator(`[data-field-id="${fieldId}"]`).first().locator('input, [contenteditable="true"]').last();
      await page.setViewportSize(phone);
      await field.evaluate((element, top) => {
        const scroller = element.closest('[data-slot="scroll-area-viewport"]')!;
        scroller.scrollTop += element.getBoundingClientRect().top - top;
      }, top);
      await field.tap();
      await expect(field).toBeFocused();
      await openKeyboard(page);
      await page.keyboard.type('abc');
      await expect(field).toBeInViewport({ratio: 1});
    }
  });
});
