import {expect, test, type Page} from '@playwright/test';

import {DemoProjectPage} from './demo-project.page';

test.describe('Adding one word after another', () => {
  test.beforeEach(async ({page}) => {
    await new DemoProjectPage(page).goto();
  });

  function dialog(page: Page) {
    return page.getByRole('dialog').filter({has: page.getByRole('heading', {name: 'New Word'})});
  }
  function field(page: Page, id: string) {
    return dialog(page).locator(`[data-field-id="${id}"]`);
  }
  function word(page: Page) {
    return field(page, 'lexemeForm').getByRole('textbox').first();
  }
  function gloss(page: Page) {
    return field(page, 'gloss').getByRole('textbox').first();
  }

  function stored(page: Page, prefix: string) {
    return page.evaluate(async (prefix) => {
      const entries = await window.__PLAYWRIGHT_UTILS__.demoApi.getEntries(undefined);
      return entries
        .filter(e => Object.values(e.lexemeForm).some(form => form.startsWith(prefix)))
        .map(e => ({
          word: Object.values(e.lexemeForm)[0],
          gloss: Object.values(e.senses[0]?.gloss ?? {})[0],
          partOfSpeech: e.senses[0]?.partOfSpeech?.name.en,
          publications: e.publishIn.length,
        }));
    }, prefix);
  }

  test('Ctrl/Cmd+Enter adds the word and starts the next one, also from a picker', async ({page}) => {
    await page.keyboard.press('ControlOrMeta+e');
    await expect(word(page)).toBeFocused();
    await page.keyboard.type('zzone');
    await gloss(page).fill('first');
    await field(page, 'partOfSpeechId').getByRole('combobox').focus();
    await page.keyboard.type('noun');
    await expect(page.getByRole('option').first()).toHaveAccessibleName('Noun');
    await page.keyboard.press('Enter');
    await expect(field(page, 'partOfSpeechId').getByRole('combobox')).toBeFocused();
    await page.keyboard.press('ControlOrMeta+Enter');

    await expect(dialog(page).getByRole('status')).toHaveText('Added "zzone"');
    await expect(word(page)).toBeFocused();
    await expect(word(page)).toHaveValue('');
    await expect(gloss(page)).toHaveValue('');
    await expect(field(page, 'partOfSpeechId').getByRole('combobox')).toHaveText(/None/);

    await page.keyboard.type('zztwo');
    await page.keyboard.press('ControlOrMeta+Enter');
    await expect(dialog(page).getByRole('status')).toHaveText('Added "zztwo"');
    const [one, two] = await stored(page, 'zz');
    expect(one).toEqual({word: 'zzone', gloss: 'first', partOfSpeech: 'Noun', publications: one.publications});
    expect(two).toEqual({word: 'zztwo', gloss: undefined, partOfSpeech: undefined, publications: one.publications});

    // the last word opens, as after adding only one
    await dialog(page).getByRole('button', {name: 'Close'}).last().press('Enter');
    await expect(dialog(page)).toBeHidden();
    await expect(page.getByRole('heading', {name: 'zztwo'}).first()).toBeVisible();
    expect(await stored(page, 'zz')).toHaveLength(2);
  });

  test('what is typed while a word is being saved goes into the next one', async ({page}) => {
    await page.evaluate(() => {
      const api = window.__PLAYWRIGHT_UTILS__.demoApi;
      const create = api.createEntry.bind(api);
      api.createEntry = async (...args) => {
        await new Promise(resolve => setTimeout(resolve, 1500));
        return create(...args);
      };
    });
    await page.keyboard.press('ControlOrMeta+e');
    await word(page).fill('zzslow');
    await page.keyboard.press('ControlOrMeta+Enter');
    await expect(word(page)).toHaveValue('');
    await page.keyboard.type('zznext');
    await expect(dialog(page).getByRole('status')).toHaveText('Added "zzslow"');
    await expect(word(page)).toHaveValue('zznext');
    await page.keyboard.press('Enter');
    await expect(dialog(page)).toBeHidden({timeout: 10_000});
    expect((await stored(page, 'zz')).map(e => e.word).sort().reverse()).toEqual(['zzslow', 'zznext']);
  });

  test('a word that could not be saved comes back', async ({page}) => {
    await page.evaluate(() => {
      window.__PLAYWRIGHT_UTILS__.demoApi.createEntry = () => Promise.reject(new Error('disk full'));
    });
    await page.keyboard.press('ControlOrMeta+e');
    await word(page).fill('zzlost');
    await gloss(page).fill('kept');
    await page.keyboard.press('ControlOrMeta+Enter');
    await expect(word(page)).toHaveValue('zzlost');
    await expect(gloss(page)).toHaveValue('kept');
    await expect(dialog(page).getByText('Added "')).toHaveCount(0);
  });

  test('a word that could not be saved is offered again when the next one was started', async ({page}) => {
    await page.evaluate(() => {
      window.__PLAYWRIGHT_UTILS__.demoApi.createEntry = () =>
        new Promise((_, reject) => setTimeout(() => reject(new Error('disk full')), 1500));
    });
    await page.keyboard.press('ControlOrMeta+e');
    await word(page).fill('zzlost');
    await gloss(page).fill('kept');
    await page.keyboard.press('ControlOrMeta+Enter');
    await expect(word(page)).toHaveValue('');
    await page.keyboard.type('zznext');
    await expect(dialog(page).getByText('Unfinished word: zzlost')).toBeVisible();
    await expect(word(page)).toHaveValue('zznext');
    await dialog(page).getByRole('button', {name: 'Continue'}).click();
    await expect(word(page)).toHaveValue('zzlost');
    await expect(gloss(page)).toHaveValue('kept');
  });

  test('a word that is missing stops it, and is asked for', async ({page}) => {
    await page.keyboard.press('ControlOrMeta+e');
    await gloss(page).fill('only a gloss');
    await page.keyboard.press('ControlOrMeta+Enter');
    await expect(dialog(page).getByText('Word or Display as is required')).toBeVisible();
    await expect(gloss(page)).toHaveValue('only a gloss');
  });

  test('is not offered where one word is needed', async ({page}) => {
    await page.getByRole('row').filter({hasNotText: 'Add to dictionary'}).first().click();
    await page.locator('[data-field-id="components"]').getByRole('button').first().click();
    await page.getByRole('dialog').getByRole('textbox').fill('zzcomponent');
    await page.getByRole('dialog').getByRole('button', {name: /Add new word|Add to dictionary|zzcomponent/}).first().click();
    await expect(dialog(page)).toBeVisible();
    await expect(dialog(page).getByRole('button', {name: 'Add and start another'})).toHaveCount(0);
    await page.keyboard.press('ControlOrMeta+Enter');
    await expect(dialog(page)).toBeHidden();
    expect(await stored(page, 'zz')).toHaveLength(1);
  });
});
