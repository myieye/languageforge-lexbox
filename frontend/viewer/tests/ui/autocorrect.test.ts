import {expect, test, type Locator, type Page} from '@playwright/test';
import {DemoProjectPage} from './demo-project.page';

function textboxes(scope: Locator | Page, fieldId: string, wsId: string): Locator {
  return scope.locator(`[data-field-id="${fieldId}"]`).locator(`input[id$="-${wsId}"], [role="textbox"][id$="-${wsId}"]`);
}

async function expectNoAutocorrect(textbox: Locator): Promise<void> {
  await expect(textbox).toHaveAttribute('autocorrect', 'off');
  await expect(textbox).toHaveAttribute('autocapitalize', 'off');
}

test.describe('Phone keyboards and vernacular text', () => {
  test('an entry turns autocorrection off in vernacular fields only', async ({page}) => {
    const projectPage = new DemoProjectPage(page);
    await projectPage.goto();
    await projectPage.entriesList.entryRows.first().click();

    for (const fieldId of ['lexemeForm', 'citationForm', 'sentence']) {
      for (const wsId of ['seh', 'seh-fonipa-x-etic']) {
        await expectNoAutocorrect(textboxes(page, fieldId, wsId).first());
      }
    }
    for (const fieldId of ['gloss', 'definition', 'note', 'translations']) {
      const textbox = textboxes(page, fieldId, 'en').first();
      await expect(textbox).toBeAttached();
      await expect(textbox).not.toHaveAttribute('autocorrect');
    }
  });

  test('the new word dialog turns it off for the word', async ({page}) => {
    await new DemoProjectPage(page).goto();
    await page.getByRole('button', {name: /new (entry|word)/i}).first().click();
    const dialog = page.getByRole('dialog');
    await expectNoAutocorrect(textboxes(dialog, 'lexemeForm', 'seh'));
    await expect(textboxes(dialog, 'gloss', 'en')).not.toHaveAttribute('autocorrect');
  });

  test('a task turns it off for a vernacular sentence', async ({page}) => {
    const projectPage = new DemoProjectPage(page);
    await projectPage.goto();
    await page.getByRole('button', {name: 'Tasks'}).first().click();
    await page.locator('[data-field-key]').filter({hasText: 'Example sentence'}).first().click();
    await page.locator('[data-task-id^="example-sentence-"]').filter({hasText: 'Chichewa'}).click();
    await projectPage.entriesList.entryRows.first().click();

    const popup = page.getByRole('dialog');
    await expectNoAutocorrect(popup.getByRole('textbox', {name: 'Chw'}));
    await expect(popup.getByRole('textbox', {name: 'Por'})).not.toHaveAttribute('autocorrect');
  });

  test('searching for a word turns it off', async ({page}) => {
    await new DemoProjectPage(page).goto();
    await expectNoAutocorrect(page.getByRole('textbox', {name: 'Filter', exact: true}));
    await page.getByRole('button', {name: 'Toggle filters'}).click();
    await expectNoAutocorrect(page.getByPlaceholder('Filter for...'));
  });
});
