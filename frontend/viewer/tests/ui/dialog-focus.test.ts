import {expect, test, type Page} from '@playwright/test';

import {DemoProjectPage} from './demo-project.page';

/** On a slow device the next frame, in which a dialog takes the focus, comes when the user is typing already. */
async function slowFrames(page: Page) {
  await page.evaluate(() => {
    const requestFrame = window.requestAnimationFrame.bind(window);
    window.requestAnimationFrame = (callback) => window.setTimeout(() => requestFrame(callback), 500);
    // how newer code can find no field to focus in Safari
    HTMLElement.prototype.checkVisibility = () => false;
  });
}

function field(page: Page, fieldId: string) {
  return page.getByRole('dialog', {name: 'New Word'}).locator(`[data-field-id="${fieldId}"] input`).first();
}

test.beforeEach(async ({page}) => {
  await new DemoProjectPage(page).goto();
});

test("a dialog that opens doesn't take the focus from the field being typed in", async ({page}) => {
  await slowFrames(page);
  await page.getByRole('button', {name: /^new( word)?$/i}).first().click();
  await field(page, 'gloss').focus(); // click() waits for frames itself
  await page.keyboard.type('student', {delay: 150});
  await expect(field(page, 'gloss')).toHaveValue('student');
  await expect(field(page, 'lexemeForm')).toHaveValue('');
});

test('a dialog that opens focuses its first field, also when frames are slow', async ({page}) => {
  await slowFrames(page);
  await page.getByRole('button', {name: /^new( word)?$/i}).first().click();
  await expect(field(page, 'lexemeForm')).toBeFocused();
});
