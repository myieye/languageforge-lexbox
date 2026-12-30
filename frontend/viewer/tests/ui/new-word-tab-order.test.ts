import {expect, test, type Locator, type Page} from '@playwright/test';
import {ViewBase} from '$lib/dotnet-types/generated-types/MiniLcm/Models/ViewBase';
import {DemoProjectPage} from './demo-project.page';

async function openNewEntryDialog(page: Page): Promise<Locator> {
  await page.getByRole('button', {name: /new (entry|word)/i}).first().click();
  const dialog = page.getByRole('dialog');
  await expect(textIn(dialog, 'lexemeForm').first()).toBeFocused();
  return dialog;
}

function textIn(dialog: Locator, field: string): Locator {
  return dialog.locator(`[data-field-id="${field}"]`).getByRole('textbox');
}

/** Presses Tab until the focus is in the field, and says which fields it was in on the way */
async function tabTo(page: Page, field: string, key = 'Tab'): Promise<string[]> {
  const passed: string[] = [];
  for (let i = 0; i < 30; i++) {
    await page.keyboard.press(key);
    const current = await page.evaluate(() => document.activeElement?.closest('[data-field-id]')?.getAttribute('data-field-id')
      ?? `outside the fields: ${document.activeElement?.textContent?.trim()}`);
    if (current === field) return [...new Set(passed)];
    passed.push(current);
  }
  throw new Error(`Never got to ${field}: ${passed.join(', ')}`);
}

test.describe('The new word dialog with the keyboard', () => {
  test('goes from the word to the gloss and the definition', async ({page}) => {
    await new DemoProjectPage(page).goto();
    const dialog = await openNewEntryDialog(page);

    expect(await tabTo(page, 'gloss')).toEqual(['lexemeForm']);
    await expect(textIn(dialog, 'gloss').first()).toBeFocused();
    expect(await tabTo(page, 'definition')).toEqual(['gloss']);
    expect(await tabTo(page, 'lexemeForm', 'Shift+Tab')).toEqual(['gloss']);
  });

  test('only passes the morph type in the Classic view', async ({page}) => {
    await new DemoProjectPage(page).goto();
    await page.locator('button:has(.i-mdi-layers)').first().click();
    await page.getByRole('radio', {name: 'FieldWorks Classic'}).click();
    await page.keyboard.press('Escape');
    await openNewEntryDialog(page);

    expect(await tabTo(page, 'gloss')).toEqual(['lexemeForm', 'morphType']);
  });

  test('the focus stays with the meaning when it is removed and added again', async ({page}) => {
    await new DemoProjectPage(page).goto();
    const dialog = await openNewEntryDialog(page);

    await dialog.getByRole('button', {name: 'Remove meaning'}).press('Enter');
    const add = dialog.getByRole('button', {name: /^add meaning$/i});
    await expect(add).toBeFocused();
    await expect(textIn(dialog, 'gloss')).toHaveCount(0);
    await add.press('Enter');
    await expect(textIn(dialog, 'gloss').first()).toBeFocused();
  });

  test('a custom view that shows Display as has it in the dialog too', async ({page}) => {
    await new DemoProjectPage(page).goto();
    await page.evaluate(base => window.__PLAYWRIGHT_UTILS__.addCustomView({
      id: crypto.randomUUID(), name: 'With Display as', base,
      entryFields: [{fieldId: 'lexemeForm'}, {fieldId: 'citationForm'}], senseFields: [{fieldId: 'gloss'}], exampleFields: [],
    }), ViewBase.FwLite);
    await page.locator('button:has(.i-mdi-layers)').first().click();
    await page.getByRole('radio', {name: 'With Display as'}).click();
    await page.keyboard.press('Escape');
    const dialog = await openNewEntryDialog(page);

    await expect(textIn(dialog, 'citationForm').first()).toBeVisible();
  });
});
