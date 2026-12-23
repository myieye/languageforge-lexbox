import {expect, test, type Locator, type Page} from '@playwright/test';
import {UserProjectRole} from '$lib/dotnet-types/generated-types/LcmCrdt/UserProjectRole';
import {DemoProjectPage} from './demo-project.page';

function picker(container: Page | Locator) {
  return container.locator('[data-field-id="partOfSpeechId"]').getByRole('combobox').first();
}

function listDialog(page: Page) {
  return page.getByRole('dialog', {name: 'Parts of speech'});
}

async function openFirstEntry(page: Page) {
  const projectPage = new DemoProjectPage(page);
  await projectPage.goto();
  await projectPage.entriesList.entryRows.filter({hasNotText: 'Add to dictionary'}).first().click();
  await expect(picker(page)).toBeVisible();
}

async function openList(page: Page, typed = '') {
  await picker(page).click();
  if (typed) await page.getByPlaceholder('Filter...').fill(typed);
  await page.getByRole('option', {name: 'Add or rename...'}).click();
  await expect(listDialog(page)).toBeVisible();
  await expect(page.getByRole('listbox')).toHaveCount(0);
}

function names(page: Page) {
  return page.evaluate(async () => {
    const api = window.__PLAYWRIGHT_UTILS__.demoApi;
    return (await api.getPartsOfSpeech()).map((pos) => pos.name.en);
  });
}

test.describe('Parts of speech', () => {
  test('adds a standard one to the project and to the meaning', async ({page}) => {
    await openFirstEntry(page);
    await openList(page, 'article');
    const dialog = listDialog(page);
    await expect(dialog.getByRole('textbox')).toHaveValue('article');
    await dialog.getByRole('button', {name: 'Add Definite article'}).click();

    await expect(dialog).toHaveCount(0);
    await expect(picker(page)).toHaveText(/Definite article/);
    await expect(picker(page)).toBeFocused();
    expect(await names(page)).toContain('Definite article');
    const saved = await page.evaluate(async () => {
      const api = window.__PLAYWRIGHT_UTILS__.demoApi;
      const entries = await api.getEntries({offset: 0, count: 100, order: {field: 'Headword', writingSystem: 'default', ascending: true} as never});
      return entries.flatMap((e) => e.senses).filter((s) => s.partOfSpeechId === '92ab3e14-e1af-4e7f-8492-e37a1f386e3f').length;
    });
    expect(saved).toBe(1);
  });

  test('offers a new name only when nothing has it, and adds it once', async ({page}) => {
    await openFirstEntry(page);
    await openList(page);
    const dialog = listDialog(page);
    const search = dialog.getByRole('textbox');
    await expect(search).toBeFocused();

    await search.fill('adverb');
    await expect(dialog.getByRole('button', {name: 'Adverb', exact: true})).toBeVisible();
    await expect(dialog.getByRole('button', {name: 'Add "adverb"'})).toHaveCount(0);

    await search.fill('Ideophone');
    await dialog.getByRole('button', {name: 'Add "Ideophone"'}).dblclick();
    await expect(dialog).toHaveCount(0);
    await expect(picker(page)).toHaveText(/Ideophone/);
    expect((await names(page)).filter((name) => name === 'Ideophone')).toHaveLength(1);
  });

  test('renames one everywhere', async ({page}) => {
    await openFirstEntry(page);
    const before = (await picker(page).innerText()).trim();
    // German isn't a language of the project, so the form doesn't show it
    await page.evaluate(async (name) => {
      const api = window.__PLAYWRIGHT_UTILS__.demoApi;
      const pos = (await api.getPartsOfSpeech()).find((p) => p.name.en === name)!;
      await api.updatePartOfSpeech(pos, {...pos, name: {...pos.name, de: 'Deutsch'}});
    }, before);
    await openList(page);
    await listDialog(page).getByRole('button', {name: `Rename ${before}`, exact: true}).click();
    const form = page.getByRole('dialog', {name: 'Rename part of speech'});
    const english = form.getByRole('textbox', {name: 'Eng'});
    await expect(english).toHaveValue(before);

    await english.fill('Adverb');
    await expect(form.getByText('This name is already in the list.')).toBeVisible();
    await expect(form.getByRole('button', {name: 'Save'})).toBeDisabled();

    await english.fill('Renamed');
    await form.getByRole('button', {name: 'Save'}).click();
    await expect(listDialog(page).getByRole('button', {name: 'Rename Renamed'})).toBeVisible();
    await page.keyboard.press('Escape');
    await expect(listDialog(page)).toHaveCount(0);
    await expect(picker(page)).toHaveText(/Renamed/);
    expect(await names(page)).not.toContain(before);
    const renamed = await page.evaluate(async () =>
      (await window.__PLAYWRIGHT_UTILS__.demoApi.getPartsOfSpeech()).find((pos) => pos.name.en === 'Renamed'),
    );
    expect(renamed!.name).toEqual({en: 'Renamed', de: 'Deutsch'});
    await expect(page.getByRole('row').getByText(before, {exact: true})).toHaveCount(0);
  });

  test('leaves the chosen value visible above the last row', async ({page}) => {
    await openFirstEntry(page);
    await picker(page).click();
    const noun = page.getByRole('option', {name: 'Noun', exact: true});
    await expect(noun).toHaveAttribute('aria-selected', 'true');
    const action = page.getByRole('option', {name: 'Add or rename...'});
    await expect(async () => {
      const [value, last] = [(await noun.boundingBox())!, (await action.boundingBox())!];
      expect(value.y + value.height).toBeLessThanOrEqual(last.y);
    }).toPass({timeout: 3000});
  });

  test('works by keyboard, also when the filter finds nothing', async ({page}) => {
    await openFirstEntry(page);
    await picker(page).press('Enter');
    await page.getByPlaceholder('Filter...').fill('Ideophone');
    await expect(page.getByText('No items found')).toBeVisible();
    await page.keyboard.press('Enter');
    await expect(listDialog(page).getByRole('textbox')).toBeFocused();
    await expect(listDialog(page).getByRole('textbox')).toHaveValue('Ideophone');
  });

  test('is not offered to Editor Lite', async ({page}) => {
    await openFirstEntry(page);
    await page.evaluate((role) => window.__PLAYWRIGHT_UTILS__.setProjectRole(role), UserProjectRole.EditorLite);
    await picker(page).click();
    await expect(page.getByRole('option', {name: 'Noun', exact: true})).toBeVisible();
    await expect(page.getByRole('option', {name: 'Add or rename...'})).toHaveCount(0);
  });

  test.describe('on a phone', () => {
    test.use({hasTouch: true, viewport: {width: 390, height: 844}});

    test('adds one from the new word dialog, which stays open', async ({page}) => {
      await new DemoProjectPage(page).goto();
      await page.getByRole('button', {name: 'New', exact: true}).tap();
      const newWord = page.getByRole('dialog', {name: 'New Word'});
      await picker(newWord).tap();
      await page.waitForTimeout(600); // drawer slide-in
      await page.getByRole('option', {name: 'Add or rename...'}).tap();
      const dialog = listDialog(page);
      await dialog.getByRole('textbox').fill('Ideophone');
      await page.waitForTimeout(600); // drawer slide-in
      await dialog.getByRole('button', {name: 'Add "Ideophone"'}).tap();
      await expect(dialog).toHaveCount(0);
      await expect(newWord).toBeVisible();
      await expect(picker(newWord)).toHaveText(/Ideophone/);
      await page.waitForTimeout(700); // vaul puts back the body style it saved
      await newWord.getByRole('button', {name: 'Cancel'}).tap();
      await expect(newWord).toHaveCount(0);
    });
  });
});
