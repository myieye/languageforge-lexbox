import {expect, test, type Page} from '@playwright/test';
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

test('the focus stays on the delete button when nothing is deleted', async ({page}) => {
  await openEntry(page);

  const button = await promptDelete(page, 'Meaning 1');
  await page.keyboard.press('Escape');

  await expect(button).toBeFocused();
});
