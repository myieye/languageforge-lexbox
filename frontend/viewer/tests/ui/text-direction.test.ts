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
  await project.selectEntryByFilter(await page.evaluate(async () => {
    const entries = await window.__PLAYWRIGHT_UTILS__.demoApi.getEntries({offset: 0, count: 100} as never);
    return entries.find(entry => entry.lexemeForm.seh && entry.senses.some(sense => sense.exampleSentences.length))!.lexemeForm.seh;
  }));
  // Fields whose writing system doesn't say the direction. The others keep that of their script, see right-to-left.test.ts
  const word = page.locator('[data-field-id="lexemeForm"] input').first();
  const sentence = page.locator('[data-field-id="sentence"] [contenteditable]').first();

  for (const field of [word, sentence]) {
    await type(field, 'ما هذا؟ (2).');
    await expect(field).toHaveCSS('direction', 'rtl');
    await type(field, 'What is this?');
    await expect(field).toHaveCSS('direction', 'ltr');
  }
});
