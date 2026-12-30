import {expect, test, type Locator} from '@playwright/test';
import {DemoProjectPage} from './demo-project.page';

async function type(field: Locator, text: string) {
  await field.click();
  await field.press('ControlOrMeta+a');
  await field.pressSequentially(text);
}

test('a field follows the direction of its text', async ({page}) => {
  const project = new DemoProjectPage(page);
  await project.goto();
  await project.selectEntryByFilter((await project.api.getEntryWithEnglishGloss()).headword);
  const gloss = page.locator('[data-field-id="gloss"] input').first();
  const definition = page.locator('[data-field-id="definition"] [contenteditable]').first();

  for (const field of [gloss, definition]) {
    await type(field, 'ما هذا؟ (2).');
    await expect(field).toHaveCSS('direction', 'rtl');
    await type(field, 'What is this?');
    await expect(field).toHaveCSS('direction', 'ltr');
  }
});
