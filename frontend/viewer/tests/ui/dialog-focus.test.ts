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
  return page.getByRole('dialog', {name: 'New word'}).locator(`[data-field-id="${fieldId}"] input`).first();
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

// Safari itself focuses a field with the autofocus attribute in the next frame, whatever has the focus by then
test('the browser leaves the focus in the field that was chosen right after the dialog opened', async ({page}) => {
  await page.evaluate(async () => {
    const button = [...document.querySelectorAll('button')].find((b) => /^new( word)?$/i.test(b.textContent.trim()));
    if (!button) throw new Error('no button for a new word');
    const gloss = new Promise<HTMLElement>((resolve) => {
      const observer = new MutationObserver(() => {
        const input = document.querySelector<HTMLElement>('[role="dialog"] [data-field-id="gloss"] input');
        if (!input) return;
        observer.disconnect();
        resolve(input);
      });
      observer.observe(document.body, {childList: true, subtree: true});
    });
    button.click();
    (await gloss).focus();
    document.addEventListener('focusin', () => document.documentElement.toggleAttribute('data-focus-moved', true), {once: true});
  });
  await page.waitForTimeout(500);
  await expect(field(page, 'gloss')).toBeFocused();
  await expect(page.locator('html[data-focus-moved]')).toHaveCount(0);
});

test("a picker's drawer on a phone focuses its filter box", async ({page}) => {
  await page.evaluate(() => {
    const domains = Array.from({length: 100}, (_, i) => ({id: crypto.randomUUID(), name: {en: `Domain ${i}`}, code: `9.${i}`, abbreviation: {}, description: {}, predefined: true}));
    window.__PLAYWRIGHT_UTILS__.demoApi.getSemanticDomains = () => Promise.resolve(domains);
  });
  await page.setViewportSize({width: 400, height: 800});
  await page.getByRole('row').filter({hasNotText: 'Add to dictionary'}).first().click();
  await page.locator('[data-field-id="semanticDomains"]').getByRole('combobox').first().click();
  await expect(page.getByPlaceholder('Filter...')).toBeFocused();
});
