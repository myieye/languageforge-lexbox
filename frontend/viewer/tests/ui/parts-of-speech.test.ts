import {expect, test, type Locator, type Page} from '@playwright/test';
import {UserProjectRole} from '$lib/dotnet-types/generated-types/LcmCrdt/UserProjectRole';
import {FwEventType} from '$lib/dotnet-types/generated-types/FwLiteShared/Events/FwEventType';
import {projectName} from '../../src/project/demo/demo-entry-data';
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

async function openTaskWithTwoMeanings(page: Page) {
  const projectPage = new DemoProjectPage(page);
  await projectPage.goto();
  const {id: entryId} = await projectPage.api.createEntryWithForms({seh: '0000'});
  const senseIds = await page.evaluate(async (entryId) => {
    const api = window.__PLAYWRIGHT_UTILS__.demoApi;
    const ids = [crypto.randomUUID(), crypto.randomUUID()];
    for (const id of ids) {
      await api.createSense(entryId, {id, entryId, definition: {}, gloss: {en: id}, semanticDomains: [], exampleSentences: [], pictures: []});
    }
    return ids;
  }, entryId);
  await page.getByRole('button', {name: 'Tasks'}).first().click();
  await page.locator('[data-field-key]').filter({hasText: 'Part of speech'}).first().click();
  await projectPage.entriesList.entryRows.filter({hasText: '0000'}).click();
  return senseIds;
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
    await search.fill('nombre');
    await expect(dialog.getByRole('button', {name: 'Noun (Nombre)', exact: true})).toBeVisible();

    // slow enough for the second click to come before the first is saved
    await page.evaluate(() => {
      const api = window.__PLAYWRIGHT_UTILS__.demoApi;
      const create = api.createPartOfSpeech.bind(api);
      api.createPartOfSpeech = async (pos) => {
        await new Promise((resolve) => setTimeout(resolve, 500));
        return create(pos);
      };
    });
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

  test('renames an old double in one language only, and can clear a name', async ({page}) => {
    await openFirstEntry(page);
    await page.evaluate(async () => {
      const api = window.__PLAYWRIGHT_UTILS__.demoApi;
      await api.createPartOfSpeech({id: crypto.randomUUID(), name: {en: 'Doubled', pt: 'Dobro'}, predefined: false});
      await api.createPartOfSpeech({id: crypto.randomUUID(), name: {en: 'Doubled'}, predefined: false});
    });
    await openList(page);
    // the list has them now, though they came after the app loaded it
    await expect(listDialog(page).getByRole('button', {name: 'Rename Doubled'})).toHaveCount(2);
    await listDialog(page).getByRole('button', {name: 'Rename Doubled'}).first().click();
    const form = page.getByRole('dialog', {name: 'Rename part of speech'});
    const portuguese = form.getByRole('textbox', {name: 'Por'});
    const save = form.getByRole('button', {name: 'Save'});
    await expect(portuguese).toHaveValue('Dobro');
    await portuguese.fill('Duplo');
    await expect(save).toBeEnabled();
    await portuguese.fill('');
    await form.getByRole('textbox', {name: 'Eng'}).fill(' ');
    await expect(save).toBeDisabled();
    await form.getByRole('textbox', {name: 'Eng'}).fill(' Once ');
    await save.click();
    await expect(listDialog(page)).toBeVisible();
    const stored = await page.evaluate(async () =>
      (await window.__PLAYWRIGHT_UTILS__.demoApi.getPartsOfSpeech()).slice(-2).map((pos) => pos.name),
    );
    expect(stored).toEqual([{en: 'Once'}, {en: 'Doubled'}]);
  });

  test('does not replace a name that was changed elsewhere meanwhile, but shows the own one to copy', async ({page}) => {
    await openFirstEntry(page);
    await openList(page);
    await listDialog(page).getByRole('button', {name: 'Rename Adverb', exact: true}).click();
    const form = page.getByRole('dialog', {name: 'Rename part of speech'});
    await form.getByRole('textbox', {name: 'Eng'}).fill('Mine');
    await form.getByRole('textbox', {name: 'Por'}).fill('Meu');
    await page.evaluate(async () => {
      const api = window.__PLAYWRIGHT_UTILS__.demoApi;
      const pos = (await api.getPartsOfSpeech()).find((p) => p.name.en === 'Adverb')!;
      await api.updatePartOfSpeech(pos, {...pos, name: {...pos.name, en: 'Theirs'}});
    });
    await form.getByRole('button', {name: 'Save'}).click();
    await expect(page.locator('[data-sonner-toast]').filter({hasText: 'were not saved'})).toContainText('Mine');
    const stored = await page.evaluate(async () =>
      (await window.__PLAYWRIGHT_UTILS__.demoApi.getPartsOfSpeech()).find((p) => p.name.en === 'Theirs')?.name,
    );
    expect(stored).toMatchObject({en: 'Theirs', pt: 'Meu'});
  });

  test('fixes the capitals of a name, and starts with the list again next time', async ({page}) => {
    await openFirstEntry(page);
    await openList(page);
    const form = page.getByRole('dialog', {name: 'Rename part of speech'});
    await listDialog(page).getByRole('button', {name: 'Rename Adverb', exact: true}).click();
    await form.getByRole('textbox', {name: 'Eng'}).fill('ADVERB');
    await expect(form.getByRole('button', {name: 'Save'})).toBeEnabled();
    await page.keyboard.press('Escape');
    await expect(form).toHaveCount(0);
    await openList(page);
    expect(await names(page)).toContain('Adverb');
  });

  test('shows the new name in the filter of the word list', async ({page}) => {
    await openFirstEntry(page);
    await page.getByRole('button', {name: 'Filters'}).click();
    await page.getByRole('combobox').filter({hasText: 'Any part of speech'}).click();
    await page.getByRole('option', {name: 'Adverb', exact: true}).click();
    await page.keyboard.press('Escape');
    await openList(page);
    await listDialog(page).getByRole('button', {name: 'Rename Adverb', exact: true}).click();
    const form = page.getByRole('dialog', {name: 'Rename part of speech'});
    await form.getByRole('textbox', {name: 'Eng'}).fill('Renamed');
    await form.getByRole('button', {name: 'Save'}).click();
    await expect(listDialog(page).getByRole('button', {name: 'Rename Renamed'})).toBeVisible();
    await page.keyboard.press('Escape');
    await expect(listDialog(page)).toHaveCount(0);
    await page.getByRole('button', {name: 'Filters'}).click();
    await expect(page.getByRole('combobox').filter({hasText: 'Renamed'}).first()).toBeVisible();
  });

  for (const eventType of [FwEventType.Sync, FwEventType.PartsOfSpeechChanged]) {
    test(`shows a name that changed elsewhere after ${eventType}`, async ({page}) => {
      await openFirstEntry(page);
      const before = (await picker(page).innerText()).trim();
      await page.evaluate(
        async ({before, projectName, projectEvent, eventType}) => {
          const api = window.__PLAYWRIGHT_UTILS__.demoApi;
          const pos = (await api.getPartsOfSpeech()).find((p) => p.name.en === before)!;
          await api.updatePartOfSpeech(pos, {...pos, name: {en: 'From afar'}});
          window.lexbox.EventBus!.notifyEvent({
            type: projectEvent,
            isGlobal: true,
            project: {name: projectName},
            event: {type: eventType, isGlobal: false},
          } as never);
        },
        {before, projectName, projectEvent: FwEventType.ProjectEvent, eventType},
      );
      await expect(picker(page)).toHaveText(/From afar/);
      await expect(page.getByRole('row').getByText(before, {exact: true})).toHaveCount(0);
    });
  }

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

  test('a save that fails keeps the dialog and what was typed', async ({page}) => {
    await openFirstEntry(page);
    const before = (await picker(page).innerText()).trim();
    await page.evaluate(() => {
      const api = window.__PLAYWRIGHT_UTILS__.demoApi;
      const create = api.createPartOfSpeech.bind(api);
      api.createPartOfSpeech = () => {
        api.createPartOfSpeech = create;
        return Promise.reject(new Error('Disk full'));
      };
    });
    await openList(page);
    const dialog = listDialog(page);
    await dialog.getByRole('textbox').fill('Ideophone');
    const add = dialog.getByRole('button', {name: 'Add "Ideophone"'});
    await add.click();
    await expect(page.getByText('Disk full').first()).toBeVisible();
    await expect(dialog.getByRole('textbox')).toHaveValue('Ideophone');
    await expect(picker(page)).toHaveText(before);

    await add.click();
    await expect(dialog).toHaveCount(0);
    await expect(picker(page)).toHaveText(/Ideophone/);
  });

  test('closing the dialog during a slow save leaves the next meaning of a task alone', async ({page}) => {
    await openTaskWithTwoMeanings(page);
    const task = page.getByRole('dialog').filter({has: page.getByRole('progressbar')});
    await page.evaluate(() => {
      const api = window.__PLAYWRIGHT_UTILS__.demoApi;
      const create = api.createPartOfSpeech.bind(api);
      api.createPartOfSpeech = async (pos) => {
        await new Promise<void>((resolve) => window.addEventListener('finish-save', () => resolve(), {once: true}));
        return create(pos);
      };
    });
    await openList(page);
    await listDialog(page).getByRole('textbox').fill('Ideophone');
    await listDialog(page).getByRole('button', {name: 'Add "Ideophone"'}).click();
    await page.keyboard.press('Escape');
    await expect(listDialog(page)).toHaveCount(0);
    const firstPicker = (await picker(task).elementHandle());
    await task.getByRole('button', {name: 'Skip'}).click();
    await expect.poll(() => firstPicker.evaluate((el) => el.isConnected)).toBe(false);

    await page.evaluate(() => window.dispatchEvent(new Event('finish-save')));
    await expect.poll(() => names(page)).toContain('Ideophone');
    await picker(task).click();
    await expect(page.getByRole('option', {name: 'Ideophone'})).toHaveAttribute('aria-selected', 'false');
  });

  test('adds one in a task, and the meaning is saved with it', async ({page}) => {
    const senseIds = await openTaskWithTwoMeanings(page);
    const task = page.getByRole('dialog').filter({has: page.getByRole('progressbar')});
    await openList(page);
    await listDialog(page).getByRole('textbox').fill('Ideophone');
    await listDialog(page).getByRole('button', {name: 'Add "Ideophone"'}).click();
    await expect(listDialog(page)).toHaveCount(0);
    await expect(picker(task)).toHaveText(/Ideophone/);
    await task.getByRole('button', {name: 'Next'}).click();
    await expect
      .poll(() =>
        page.evaluate(async (ids) => {
          const api = window.__PLAYWRIGHT_UTILS__.demoApi;
          const senses = (await api.getEntries({offset: 0, count: 5000, order: {field: 'Headword', writingSystem: 'default', ascending: true} as never}))
            .flatMap((e) => e.senses);
          return ids.map((id) => senses.find((s) => s.id === id)?.partOfSpeech?.name.en);
        }, senseIds),
      )
      .toEqual(['Ideophone', undefined]);
  });

  test('Escape closes one dialog at a time', async ({page}) => {
    await new DemoProjectPage(page).goto();
    await page.getByRole('button', {name: 'New Word'}).click();
    const newWord = page.getByRole('dialog', {name: 'New Word'});
    await picker(newWord).click();
    await page.getByRole('option', {name: 'Add or rename...'}).click();
    await expect(listDialog(page).getByRole('textbox')).toBeFocused();
    await page.keyboard.press('Escape');
    await expect(listDialog(page)).toHaveCount(0);
    await expect(newWord).toBeVisible();
    await expect(picker(newWord)).toBeFocused();
  });

  test('returns to the search box after a cancelled rename', async ({page}) => {
    await openFirstEntry(page);
    await openList(page);
    await listDialog(page).getByRole('button', {name: 'Rename Adverb', exact: true}).click();
    const form = page.getByRole('dialog', {name: 'Rename part of speech'});
    await expect(form.getByRole('textbox', {name: 'Eng'})).toBeFocused();
    await form.getByRole('button', {name: 'Cancel'}).click();
    await expect(listDialog(page).getByRole('textbox')).toBeFocused();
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
