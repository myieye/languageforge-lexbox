import {expect, test, type Locator, type Page} from '@playwright/test';
import {DemoProjectPage} from './demo-project.page';

const LEXEME = 'zedword';

function morphTypeField(page: Page): Locator {
  return page.locator('[data-field-id="morphType"]:visible');
}

async function openWord(page: Page, morphType: string, withComponent = false): Promise<string> {
  const project = new DemoProjectPage(page);
  await project.goto();
  await page.locator('button:has(.i-mdi-layers)').first().click();
  await page.getByRole('radio', {name: /FieldWorks Classic/}).click();
  await page.keyboard.press('Escape');
  const id = await page.evaluate(async ({lexeme, morphType, withComponent}) => {
    const api = window.__PLAYWRIGHT_UTILS__.demoApi;
    const [other] = await api.getEntries(undefined);
    const id = crypto.randomUUID();
    const component = {
      id: crypto.randomUUID(), complexFormEntryId: id, complexFormHeadword: lexeme,
      componentEntryId: other.id, componentHeadword: 'part',
    };
    await api.createEntry({
      ...other, id, lexemeForm: {seh: lexeme}, citationForm: {}, morphType: morphType as typeof other.morphType,
      components: withComponent ? [component] : [], complexForms: [], senses: [],
    }, {} as Parameters<typeof api.createEntry>[1]);
    return id;
  }, {lexeme: LEXEME, morphType, withComponent});
  await project.selectEntryByFilter(LEXEME);
  return id;
}

async function savedMorphType(page: Page, id: string): Promise<string | undefined> {
  return page.evaluate(async (id) => (await window.__PLAYWRIGHT_UTILS__.demoApi.getEntry(id))?.morphType, id);
}

test.describe('Morph type of an existing entry', () => {
  test('changes within the family, and blocks the rest with a reason', async ({page}) => {
    const id = await openWord(page, 'Suffix');
    const select = morphTypeField(page).getByRole('combobox');
    await expect(select).toHaveText('suffix');
    await select.click();

    const stem = page.getByRole('option', {name: 'stem (Only possible in FieldWorks Classic)', exact: true});
    await expect(stem).toHaveAttribute('aria-disabled', 'true');
    await expect(stem).toContainText('Only possible in FieldWorks Classic');
    await expect(page.getByRole('option', {name: /^circumfix/})).toHaveAttribute('aria-disabled', 'true');
    await stem.click({force: true});
    await expect(stem).toBeVisible();
    expect(await savedMorphType(page, id)).toBe('Suffix');

    await page.getByRole('option', {name: 'prefix', exact: true}).click();
    await expect(select).toHaveText('prefix');
    await expect.poll(() => savedMorphType(page, id)).toBe('Prefix');
    await expect(page.getByRole('row', {name: `${LEXEME}-`}).or(page.getByRole('button', {name: `${LEXEME}-`})).first()).toBeVisible();
  });

  test('a word with components can become a phrase but not a root', async ({page}) => {
    const id = await openWord(page, 'Stem', true);
    const select = morphTypeField(page).getByRole('combobox');
    await select.click();
    for (const root of ['root', 'bound root']) {
      await expect(page.getByRole('option', {name: `${root} (Remove the components first)`, exact: true}))
        .toHaveAttribute('aria-disabled', 'true');
    }
    await page.getByRole('option', {name: 'phrase', exact: true}).click();
    await expect.poll(() => savedMorphType(page, id)).toBe('Phrase');
  });

  test('a word without components can become a root', async ({page}) => {
    const id = await openWord(page, 'Stem');
    await morphTypeField(page).getByRole('combobox').click();
    await page.getByRole('option', {name: 'root', exact: true}).click();
    await expect.poll(() => savedMorphType(page, id)).toBe('Root');
  });

  test('a circumfix stays read-only', async ({page}) => {
    await openWord(page, 'Circumfix');
    const field = morphTypeField(page).getByRole('textbox');
    await expect(field).toHaveText('circumfix');
    await expect(field).toHaveAttribute('aria-readonly', 'true');
  });

  test('blocked types show their reason on a phone', async ({page}) => {
    const id = await openWord(page, 'Stem');
    await page.setViewportSize({width: 390, height: 780});
    await morphTypeField(page).getByRole('combobox').click();
    await expect(page.getByRole('dialog').getByText('Only possible in FieldWorks Classic').first()).toBeVisible();
    await page.getByRole('option', {name: 'phrase', exact: true}).click();
    await expect.poll(() => savedMorphType(page, id)).toBe('Phrase');
  });

  test('a refused type is put back, so later edits can still be saved', async ({page}) => {
    const id = await openWord(page, 'Stem');
    await page.evaluate(() => {
      const api = window.__PLAYWRIGHT_UTILS__.demoApi;
      const updateEntry = api.updateEntry.bind(api);
      // e.g. another device just added a component, and the open entry doesn't show it yet
      api.updateEntry = (before, after) => before.morphType === after.morphType
        ? updateEntry(before, after)
        : Promise.reject(new Error('Refused morph type'));
    });
    const select = morphTypeField(page).getByRole('combobox');
    const citationForm = page.locator('[data-field-id="citationForm"]:visible').getByRole('textbox').first();
    await select.click();
    await page.getByRole('option', {name: 'root', exact: true}).click();
    await expect(page.getByText(`Some of your last changes to "${LEXEME}" were not saved`)).toBeVisible();
    await expect(select).toHaveText('stem');

    await citationForm.fill('typed later');
    await citationForm.blur();

    await expect.poll(() => page.evaluate(async (id) =>
      Object.values((await window.__PLAYWRIGHT_UTILS__.demoApi.getEntry(id))?.citationForm ?? {}), id)).toContain('typed later');
    expect(await savedMorphType(page, id)).toBe('Stem');
  });
});
