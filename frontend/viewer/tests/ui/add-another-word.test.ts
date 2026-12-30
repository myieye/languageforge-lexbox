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

    await expect(dialog(page).getByText('Added "')).toHaveText('Added "zzone"');
    await expect(word(page)).toBeFocused();
    await expect(word(page)).toHaveValue('');
    await expect(gloss(page)).toHaveValue('');
    await expect(field(page, 'partOfSpeechId').getByRole('combobox')).toHaveText(/None/);

    await page.keyboard.type('zztwo');
    await page.keyboard.press('ControlOrMeta+Enter');
    await expect(dialog(page).getByText('Added "')).toHaveText('Added "zztwo"');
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
    await expect(dialog(page).getByText('Added "')).toHaveText('Added "zzslow"');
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

  test('a word that could not be saved leaves the next one alone, and can be tried again', async ({page}) => {
    await page.evaluate(() => {
      const api = window.__PLAYWRIGHT_UTILS__.demoApi;
      const create = api.createEntry.bind(api);
      api.createEntry = async () => {
        await new Promise(resolve => setTimeout(resolve, 1500));
        api.createEntry = create;
        throw new Error('disk full');
      };
    });
    await page.keyboard.press('ControlOrMeta+e');
    await word(page).fill('zzlost');
    await page.keyboard.press('ControlOrMeta+Enter');
    await expect(word(page)).toHaveValue('');
    await page.keyboard.type('zznext');
    const alert = dialog(page).getByRole('alert').filter({hasText: '"zzlost" could not be added.'});
    await expect(alert).toBeVisible();
    await expect(word(page)).toHaveValue('zznext');
    await alert.getByRole('button', {name: 'Try again'}).click();
    await expect(alert).toHaveCount(0);
    await expect(dialog(page).getByText('Added "zzlost"')).toBeVisible();
    await expect(word(page)).toHaveValue('zznext');
    expect(await stored(page, 'zz')).toHaveLength(1);
  });

  /** Each save takes a while, the first one longest; the words in `failing` fail the first time. */
  async function slowSaves(page: Page, failing: string[] = []) {
    await page.evaluate(failing => {
      const api = window.__PLAYWRIGHT_UTILS__.demoApi;
      const create = api.createEntry.bind(api);
      let delay = 1500;
      api.createEntry = async (entry, options) => {
        const wait = delay;
        delay = 500;
        await new Promise(resolve => setTimeout(resolve, wait));
        const index = failing.indexOf(Object.values(entry.lexemeForm)[0]);
        if (index < 0) return create(entry, options);
        failing.splice(index, 1);
        throw new Error('disk full');
      };
    }, failing);
  }

  test('words typed faster than they are saved are all added, in order', async ({page}) => {
    await slowSaves(page);
    const saved: string[] = [];
    await page.exposeFunction('onSaved', (word: string) => saved.push(word));
    await page.evaluate(() => {
      const api = window.__PLAYWRIGHT_UTILS__.demoApi;
      const create = api.createEntry.bind(api);
      api.createEntry = async (entry, options) => {
        const created = await create(entry, options);
        (window as unknown as {onSaved: (word: string) => void}).onSaved(Object.values(entry.lexemeForm)[0]);
        return created;
      };
    });
    await page.keyboard.press('ControlOrMeta+e');
    await expect(word(page)).toBeFocused();
    for (const name of ['zzone', 'zztwo']) {
      await page.keyboard.type(name);
      await page.keyboard.press('ControlOrMeta+Enter');
      await expect(word(page)).toHaveValue('', {timeout: 1000});
    }
    await page.keyboard.type('zzthree');
    await page.keyboard.press('Enter');
    await expect(dialog(page)).toBeHidden({timeout: 10_000});
    expect(saved).toEqual(['zzone', 'zztwo', 'zzthree']);
    expect(await stored(page, 'zz')).toHaveLength(3);
    await expect(page.locator('header').getByRole('heading', {name: 'zzthree'})).toBeVisible();
  });

  test('a word that could not be saved comes back when the dialog was closed meanwhile', async ({page}) => {
    await slowSaves(page, ['zzlost']);
    await page.keyboard.press('ControlOrMeta+e');
    await word(page).fill('zzlost');
    await page.keyboard.press('ControlOrMeta+Enter');
    await expect(word(page)).toHaveValue('');
    await page.keyboard.press('Escape');
    await expect(dialog(page)).toBeHidden();
    const alert = dialog(page).getByRole('alert').filter({hasText: '"zzlost" could not be added.'});
    await expect(alert).toBeVisible();
    await alert.getByRole('button', {name: 'Try again'}).click();
    await expect(alert).toHaveCount(0);
    expect(await stored(page, 'zz')).toHaveLength(1);
  });

  test('Enter does not close on a word that could not be saved', async ({page}) => {
    await slowSaves(page, ['zzlost']);
    await page.keyboard.press('ControlOrMeta+e');
    await word(page).fill('zzlost');
    await page.keyboard.press('ControlOrMeta+Enter');
    await expect(word(page)).toHaveValue('');
    await page.keyboard.type('zzlast');
    await page.keyboard.press('Enter');
    await expect(dialog(page).getByText('Added "')).toHaveText('Added "zzlast"');
    await expect(word(page)).toHaveValue('');
    const alert = dialog(page).getByRole('alert').filter({hasText: '"zzlost" could not be added.'});
    await alert.getByRole('button', {name: 'Try again'}).click();
    await expect(alert).toHaveCount(0);
    expect((await stored(page, 'zz')).map(e => e.word)).toEqual(['zzlast', 'zzlost']);
  });

  test('a word that could not be saved is still there the next time, until it is discarded', async ({page}) => {
    await slowSaves(page, ['zzlost']);
    await page.keyboard.press('ControlOrMeta+e');
    await word(page).fill('zzlost');
    await page.keyboard.press('ControlOrMeta+Enter');
    await expect(word(page)).toHaveValue('');
    await page.keyboard.type('zznext');
    const alert = dialog(page).getByRole('alert').filter({hasText: '"zzlost" could not be added.'});
    await expect(alert).toBeVisible();
    await page.keyboard.press('Escape');
    await expect(dialog(page)).toBeHidden();
    await page.keyboard.press('ControlOrMeta+e');
    await expect(alert).toBeVisible();
    await alert.getByRole('button', {name: 'Discard'}).click();
    await expect(alert).toHaveCount(0);
    await word(page).fill('zzlast');
    await page.keyboard.press('Enter');
    await expect(dialog(page)).toBeHidden();
    expect((await stored(page, 'zz')).map(e => e.word)).toEqual(['zzlast']);
  });

  test('a save that ends after the dialog was closed leaves the next dialog alone', async ({page}) => {
    await slowSaves(page);
    await page.keyboard.press('ControlOrMeta+e');
    await word(page).fill('zzfirst');
    await page.keyboard.press('Enter');
    await page.keyboard.press('Escape');
    await expect(dialog(page)).toBeHidden();
    await page.keyboard.press('ControlOrMeta+e');
    await word(page).fill('zzsecond');
    await expect.poll(() => stored(page, 'zz')).toHaveLength(1);
    await page.waitForTimeout(500);
    await expect(word(page)).toHaveValue('zzsecond');
  });

  test('a word taken from the search does not come back in the next one', async ({page}) => {
    await page.getByRole('textbox', {name: 'Filter'}).fill('zzsearched');
    await page.getByRole('row').filter({hasText: 'Add to dictionary'}).click();
    await expect(word(page)).toHaveValue('zzsearched');
    await word(page).press('ControlOrMeta+Enter');
    await expect(dialog(page).getByText('Added "zzsearched"')).toBeVisible();
    await expect(word(page)).toHaveValue('');
  });

  test('Ctrl/Cmd+Enter while an input method is composing adds nothing', async ({page}) => {
    await page.keyboard.press('ControlOrMeta+e');
    await word(page).fill('zzhalf');
    await word(page).evaluate(input => {
      const isApple = /Mac/.test(navigator.platform);
      const init = {key: 'Enter', ctrlKey: !isApple, metaKey: isApple, bubbles: true, cancelable: true};
      input.dispatchEvent(new KeyboardEvent('keydown', {...init, isComposing: true}));
      input.dispatchEvent(new KeyboardEvent('keydown', {...init, keyCode: 229}));
    });
    await page.waitForTimeout(500);
    await expect(word(page)).toHaveValue('zzhalf');
    expect(await stored(page, 'zz')).toHaveLength(0);
  });

  test('a morph type that was picked comes back with the word', async ({page}) => {
    await page.locator('button:has(.i-mdi-layers)').first().click();
    await page.getByRole('radio', {name: /FieldWorks Classic/}).click();
    await page.keyboard.press('Escape');
    await page.evaluate(() => {
      window.__PLAYWRIGHT_UTILS__.demoApi.createEntry = () => Promise.reject(new Error('disk full'));
    });
    await page.keyboard.press('ControlOrMeta+e');
    const dialog = page.getByRole('dialog').filter({has: page.getByRole('heading', {name: 'New Entry'})});
    const morphType = dialog.locator('[data-field-id="morphType"]:visible').getByRole('combobox');
    await dialog.locator('[data-field-id="lexemeForm"] input').first().fill('zzroot');
    await morphType.click();
    await page.getByRole('option', {name: 'root', exact: true}).click();
    await expect(morphType).toHaveText('root');
    await page.keyboard.press('ControlOrMeta+Enter');
    await expect(page.getByText('disk full').first()).toBeVisible();
    await expect(dialog.locator('[data-field-id="lexemeForm"] input').first()).toHaveValue('zzroot');
    await expect(morphType).toHaveText('root');
  });

  test('going to a possible duplicate opens that one, not the last one added', async ({page}) => {
    await page.keyboard.press('ControlOrMeta+e');
    await word(page).fill('zzadded');
    await page.keyboard.press('ControlOrMeta+Enter');
    await expect(dialog(page).getByText('Added "zzadded"')).toBeVisible();
    await word(page).fill('baba');
    await dialog(page).getByText(/already exist/i).first().click(); // the first match starts expanded
    await dialog(page).getByRole('button', {name: 'Go to word'}).click();
    await expect(dialog(page)).toBeHidden();
    await page.waitForTimeout(500);
    await expect(page.locator('header').getByRole('heading', {name: 'baba'})).toBeVisible();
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
    // in the field: WebKit focuses it late
    await word(page).press('ControlOrMeta+Enter');
    await expect(dialog(page)).toBeHidden();
    expect(await stored(page, 'zz')).toHaveLength(1);
  });
});
