import {expect, test, type Locator, type Page} from '@playwright/test';
import {MorphTypeKind} from '$lib/dotnet-types/generated-types/MiniLcm/Models/MorphTypeKind';
import {DemoProjectPage} from './demo-project.page';

async function openEntry(page: Page) {
  const projectPage = new DemoProjectPage(page);
  await projectPage.goto();
  const headword = await page.evaluate(async (morphType) => {
    const id = crypto.randomUUID();
    const headword = `focus${id.slice(0, 6)}`;
    const senses = ['one', 'two'].map(gloss => {
      const senseId = crypto.randomUUID();
      return {
        id: senseId, entryId: id, gloss: {en: gloss}, definition: {}, partOfSpeechId: undefined, semanticDomains: [], pictures: [],
        exampleSentences: ['first', 'second'].map(text => ({
          id: crypto.randomUUID(), senseId, sentence: {seh: {spans: [{text, ws: 'seh'}]}}, translations: [], reference: undefined,
        })),
      };
    });
    await window.__PLAYWRIGHT_UTILS__.demoApi.createEntry({
      id, lexemeForm: {seh: headword}, citationForm: {}, note: {}, literalMeaning: {}, morphType, senses,
      components: [], complexForms: [], variantOf: [], variants: [], complexFormTypes: [], publishIn: [], homographNumber: 0,
    }, {includeComplexFormsAndComponents: true, autoAddMainPublication: false});
    return headword;
  }, MorphTypeKind.Stem);
  await projectPage.selectEntryByFilter(headword);
  await expect(heading(page, 'Meaning 2')).toBeVisible();
}

function heading(page: Page, name: string) {
  return page.getByRole('heading', {name, exact: true});
}

async function promptDelete(page: Page, name: string) {
  const button = heading(page, name).first().locator('..').getByRole('button').last();
  await button.focus();
  await page.keyboard.press('Enter');
  await expect(page.getByRole('alertdialog')).toBeVisible();
  return button;
}

async function confirmDelete(page: Page) {
  await page.getByRole('alertdialog').getByRole('button', {name: /^Delete/}).focus();
  await page.keyboard.press('Enter');
  await expect(page.getByRole('alertdialog')).toBeHidden();
}

test('the focus goes to the next meaning, then to the add button', async ({page}) => {
  await openEntry(page);

  await promptDelete(page, 'Meaning 1');
  await confirmDelete(page);
  await expect(heading(page, 'Meaning 2')).toBeHidden();
  await expect(heading(page, 'Meaning 1')).toBeFocused();

  await promptDelete(page, 'Meaning 1');
  await confirmDelete(page);
  await expect(page.getByRole('button', {name: 'Add Meaning'})).toBeFocused();
});

test('the focus goes to the next example, then to the add button', async ({page}) => {
  await openEntry(page);

  await promptDelete(page, 'Example 1');
  await confirmDelete(page);
  await expect(heading(page, 'Example 1').first()).toBeFocused();

  await promptDelete(page, 'Example 1');
  await confirmDelete(page);
  await expect(page.getByRole('button', {name: 'Add Example'}).first()).toBeFocused();
});

test('an example is deleted although the word changed elsewhere while the question was open', async ({page}) => {
  await openEntry(page);
  await promptDelete(page, 'Example 1');
  await page.evaluate(async () => {
    const {demoApi} = window.__PLAYWRIGHT_UTILS__;
    const headword = document.querySelector('[data-field-id="lexemeForm"] input') as HTMLInputElement;
    const entry = (await demoApi.searchEntries(headword.value))[0];
    await demoApi.updateEntry(entry, {...entry, citationForm: {seh: 'changed elsewhere'}});
  });
  await expect(page.locator('[data-field-id="citationForm"] input').first()).toHaveValue('changed elsewhere');

  await confirmDelete(page);
  await expect(heading(page, 'Example 2')).toHaveCount(1); // the one of the other meaning
  const saved = () => page.evaluate(async () => (await window.__PLAYWRIGHT_UTILS__.demoApi.searchEntries('changed elsewhere'))
    .map(({senses}) => senses.map(({exampleSentences}) => exampleSentences.length)));
  await expect.poll(saved).toEqual([[1, 2]]);
});

test('the focus stays on the delete button when nothing is deleted', async ({page}) => {
  await openEntry(page);

  const button = await promptDelete(page, 'Meaning 1');
  await page.keyboard.press('Escape');

  await expect(button).toBeFocused();
});

test.describe('Focus after deleting', () => {
  test.beforeEach(async ({page}) => {
    await new DemoProjectPage(page).goto();
    await page.getByRole('row').filter({hasNotText: 'Add to dictionary'}).first().click();
    await expect(page.getByRole('button', {name: 'Add example'}).first()).toBeVisible();
  });

  async function deleteWithKeyboard(page: Page, deleteButton: Locator) {
    await deleteButton.focus();
    await page.keyboard.press('Enter');
    const dialog = page.getByRole('alertdialog');
    await expect(dialog).toBeVisible();
    await dialog.getByRole('button', {name: /^Delete/}).press('Enter');
    await expect(dialog).toHaveCount(0);
  }

  function headerButton(page: Page, heading: RegExp) {
    return page.getByRole('heading', {name: heading}).locator('..').getByRole('button').last();
  }

  test('an example leaves it on the button to add one', async ({page}) => {
    const count = await page.getByRole('heading', {name: /^Example/}).count();
    await deleteWithKeyboard(page, headerButton(page, /^Example 1/));
    await expect(page.getByRole('heading', {name: /^Example/})).toHaveCount(count - 1);
    await expect(page.getByRole('button', {name: 'Add example'}).first()).toBeFocused();
  });

  test('a meaning leaves it on the button to add one', async ({page}) => {
    await deleteWithKeyboard(page, headerButton(page, /^Meaning 1/));
    await expect(page.getByRole('heading', {name: /^Meaning/})).toHaveCount(0);
    await expect(page.getByRole('button', {name: 'Add meaning'})).toBeFocused();
  });
});

// As in a FieldWorks project opened directly: no history to restore it from
test('without a history the app says that a deleted meaning or example does not come back', async ({page}) => {
  await openEntry(page);
  for (const name of ['Meaning 1', 'Example 1']) {
    await promptDelete(page, name);
    await expect(page.getByRole('alertdialog')).toContainText("This can't be undone in this project.");
    await page.getByRole('alertdialog').getByRole('button', {name: "Don't delete"}).click();
    await expect(page.getByRole('alertdialog')).toBeHidden();
  }
});
