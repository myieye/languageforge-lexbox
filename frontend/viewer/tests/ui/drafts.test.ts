import {expect, test, type Locator, type Page} from '@playwright/test';

import type {IEntry} from '$lib/dotnet-types';
import {DemoProjectPage} from './demo-project.page';

/** The ways out of a dialog that are not a decision about what was typed. */
const waysOut: Record<string, (dialog: Locator) => Promise<void>> = {
  'pressing Escape': (dialog) => dialog.page().keyboard.press('Escape'),
  'a click outside': (dialog) => dialog.page().mouse.click(5, 5),
};

function connection(page: Page, state: 'lost' | 'restored') {
  return page.evaluate((state) => window.dispatchEvent(new Event(`fwlite-connection-${state}`)), state);
}

function collectErrors(page: Page) {
  const errors: string[] = [];
  page.on('pageerror', (error) => {
    // harmless, and the app's global error handler ignores it too. WebKit reports it here, Chromium doesn't
    if (!error.message.includes('ResizeObserver loop')) errors.push(error.message);
  });
  return errors;
}

test.describe('Text typed in a task', () => {
  const TASK = '/testing/project-view/tasks?taskId=sense-no-definition-en';
  let ids: string[];

  test.beforeEach(async ({page}) => {
    await page.goto(TASK);
    await page.waitForFunction(() => window.__PLAYWRIGHT_UTILS__?.demoApi);
    ids = await page.evaluate(async () => {
      const api = window.__PLAYWRIGHT_UTILS__.demoApi;
      const ids: string[] = [];
      for (const name of ['!!one', '!!two']) {
        const id = crypto.randomUUID();
        ids.push(id);
        await api.createEntry({
          id, lexemeForm: {seh: name}, citationForm: {}, note: {}, literalMeaning: {},
          senses: [{id: crypto.randomUUID(), entryId: id, gloss: {en: 'gloss'}, definition: {}, semanticDomains: [], exampleSentences: [], pictures: []}],
          components: [], complexForms: [], variantOf: [], variants: [], complexFormTypes: [], publishIn: [],
        } as unknown as IEntry, {includeComplexFormsAndComponents: true, autoAddMainPublication: false});
      }
      return ids;
    });
  });

  const open = async (page: Page, name: string) => {
    await page.getByRole('row', {name}).click();
    const field = page.getByRole('dialog').locator('.ProseMirror');
    await expect(field).toBeFocused();
    return field;
  };
  const definition = (page: Page, i: number) => page.evaluate(async (id) => {
    const entry = await window.__PLAYWRIGHT_UTILS__.demoApi.getEntry(id);
    return entry!.senses[0].definition.en;
  }, ids[i]);
  const saved = (text: string) => ({spans: [expect.objectContaining({text, ws: 'en'})]});
  async function countSaves(page: Page) {
    await page.evaluate(() => {
      const api = window.__PLAYWRIGHT_UTILS__.demoApi;
      document.body.dataset.saves = '0';
      const updateEntry = api.updateEntry.bind(api);
      api.updateEntry = (before, after) => {
        document.body.dataset.sensesBefore = (document.body.dataset.sensesBefore ?? '') + before.senses.length;
        document.body.dataset.saves = String(Number(document.body.dataset.saves) + 1);
        return updateEntry(before, after);
      };
    });
  }

  const closing = {
    ...waysOut,
    'clicking Close': (dialog: Locator) => dialog.getByRole('button', {name: 'Close'}).last().click(),
  };
  for (const [way, leave] of Object.entries(closing)) {
    test(`is saved once by ${way}`, async ({page}) => {
      const errors = collectErrors(page);
      const field = await open(page, '!!one');
      await countSaves(page);
      await field.pressSequentially('half a defini');
      await leave(page.getByRole('dialog'));
      await expect(page.getByRole('dialog')).toBeHidden();
      await expect.poll(() => definition(page, 0)).toEqual(saved('half a defini'));
      await expect(page.locator('body')).toHaveAttribute('data-saves', '1');
      await expect(page.getByRole('row', {name: '!!two'})).toBeVisible();
      expect(errors).toEqual([]);
    });
  }

  for (const [way, leave] of Object.entries(closing)) {
    test(`is saved as a new example by ${way}, and the list stays usable`, async ({page}) => {
      const errors = collectErrors(page);
      await page.evaluate(() => {
        history.pushState({}, '', '/testing/project-view/tasks?taskId=example-sentence-seh');
        window.dispatchEvent(new PopStateEvent('popstate'));
      });
      await expect(page.getByText('Example sentence').first()).toBeVisible();
      await page.getByRole('row', {name: '!!one'}).click();
      const dialog = page.getByRole('dialog');
      const field = dialog.locator('.ProseMirror').first();
      await expect(field).toBeFocused();
      await field.pressSequentially('half a sent');
      await leave(dialog);
      await expect(dialog).toBeHidden();
      const examples = () => page.evaluate(async (id) =>
        (await window.__PLAYWRIGHT_UTILS__.demoApi.getEntry(id))!.senses[0].exampleSentences.map((e) => e.sentence.seh), ids[0]);
      await expect.poll(examples).toEqual([{spans: [expect.objectContaining({text: 'half a sent', ws: 'seh'})]}]);
      await expect(page.getByRole('grid')).toBeVisible();
      expect(errors).toEqual([]);
    });
  }

  test('is saved when the page is hidden', async ({page}) => {
    const field = await open(page, '!!one');
    await countSaves(page);
    await field.pressSequentially('hidden');
    await page.evaluate(() => window.dispatchEvent(new Event('pagehide')));
    await expect.poll(() => definition(page, 0)).toEqual(saved('hidden'));
    await expect(field).toBeFocused();
    await page.keyboard.press('Escape');
    await expect(page.getByRole('dialog')).toBeHidden();
    await expect(page.locator('body')).toHaveAttribute('data-saves', '1');
  });

  test('after the page was hidden is saved by Skip too, as the word does not come up again', async ({page}) => {
    const field = await open(page, '!!one');
    await field.pressSequentially('half');
    await page.evaluate(() => window.dispatchEvent(new Event('pagehide')));
    await field.pressSequentially(' and half');
    await page.getByRole('dialog').getByRole('button', {name: 'Skip'}).click();
    await expect.poll(() => definition(page, 0)).toEqual(saved('half and half'));
  });

  test('counts as done when the task is closed', async ({page}) => {
    const field = await open(page, '!!one');
    await field.pressSequentially('done');
    await page.keyboard.press('Escape');
    await expect(page.getByRole('dialog')).toBeHidden();
    await open(page, '!!two');
    await expect(page.getByRole('dialog').getByText('1 of 10 done')).toBeVisible();
  });

  test('is saved by Back', async ({page}) => {
    const errors = collectErrors(page);
    // Back leaves the task on a computer
    await page.evaluate(() => {
      history.pushState({}, '', '/testing/project-view/tasks');
      window.dispatchEvent(new PopStateEvent('popstate'));
    });
    await page.locator('[data-recent-task-id="sense-no-definition-en"]').click();
    const field = await open(page, '!!one');
    await countSaves(page);
    await field.pressSequentially('before Back');
    await page.goBack();
    await expect(field).toBeHidden();
    await expect.poll(() => definition(page, 0)).toEqual(saved('before Back'));
    await expect(page.locator('body')).toHaveAttribute('data-saves', '1');
    expect(errors).toEqual([]);
  });

  test('is not saved by Skip, but still there when the word comes up again', async ({page}) => {
    const dialog = page.getByRole('dialog');
    await countSaves(page);
    let field = await open(page, '!!one');
    await field.pressSequentially('not sure');
    await dialog.getByRole('button', {name: 'Skip'}).click();
    await expect(dialog.getByText('!!two')).toBeVisible();
    await expect(dialog.locator('.ProseMirror')).toHaveText('');
    await dialog.getByRole('button', {name: 'Close'}).last().click();
    await expect(dialog).toBeHidden();
    expect(await definition(page, 0)).toBeUndefined();
    await expect(page.locator('body')).toHaveAttribute('data-saves', '0');

    field = await open(page, '!!one');
    await expect(field).toHaveText('not sure');
    await dialog.getByRole('button', {name: 'Next'}).click();
    await expect.poll(() => definition(page, 0)).toEqual(saved('not sure'));
    await expect(page.locator('body')).toHaveAttribute('data-saves', '1');
  });

  test('opening and closing a word saves nothing, also one without a meaning', async ({page}) => {
    const {id} = await new DemoProjectPage(page).api.createEntryWithHeadword('!!none');
    await countSaves(page);
    await open(page, '!!none');
    await page.keyboard.press('Escape');
    await expect(page.getByRole('dialog')).toBeHidden();
    await expect(page.locator('body')).toHaveAttribute('data-saves', '0');

    // the new meaning is added once
    const field = await open(page, '!!none');
    await field.pressSequentially('a');
    await page.evaluate(() => window.dispatchEvent(new Event('pagehide')));
    await field.pressSequentially('b');
    await page.keyboard.press('Escape');
    await expect(page.locator('body')).toHaveAttribute('data-saves', '2');
    await expect(page.locator('body')).toHaveAttribute('data-senses-before', '01');
    const senses = await page.evaluate(async (id) => (await window.__PLAYWRIGHT_UTILS__.demoApi.getEntry(id))!.senses, id);
    expect(senses.map((s) => s.definition.en)).toEqual([saved('ab')]);
  });

  test('kept by Skip is not saved by closing before the next word shows', async ({page}) => {
    const dialog = page.getByRole('dialog');
    const field = await open(page, '!!one');
    await field.pressSequentially('not sure');
    await page.evaluate(async () => {
      const buttons = [...document.querySelectorAll<HTMLElement>('[role=dialog] button')];
      buttons.find((b) => b.textContent?.trim() === 'Skip')!.click();
      // right after it is kept, so that the next word isn't there yet
      while (!JSON.stringify({...sessionStorage}).includes('not sure')) await Promise.resolve();
      window.dispatchEvent(new Event('pagehide'));
    });
    await expect(dialog.getByText('!!two')).toBeVisible();
    expect(await definition(page, 0)).toBeUndefined();
  });

  test('and kept by Skip is there when the word got a meaning since', async ({page}) => {
    const {api} = new DemoProjectPage(page);
    const {id} = await api.createEntryWithHeadword('!!none');
    const dialog = page.getByRole('dialog');
    const addMeaning = () => page.evaluate(async (id) => {
      const api = window.__PLAYWRIGHT_UTILS__.demoApi;
      const entry = (await api.getEntry(id))!;
      await api.updateEntry(entry, {...entry, senses: [{
        id: '11111111-1111-4111-8111-111111111111', entryId: id, gloss: {en: 'added elsewhere'}, definition: {},
        semanticDomains: [], exampleSentences: [], pictures: [],
      }]});
    }, id);
    async function skipAndClose() {
      await dialog.getByRole('button', {name: 'Skip'}).click();
      await expect(dialog.getByText('!!one').or(dialog.getByText('!!two'))).toBeVisible();
      await page.keyboard.press('Escape');
      await expect(dialog).toBeHidden();
    }
    let field = await open(page, '!!none');
    await field.pressSequentially('not sure');
    await skipAndClose();
    await addMeaning();
    await expect(page.getByRole('row', {name: /!!none.*added elsewhere/})).toBeVisible();
    field = await open(page, '!!none');
    await expect(field).toHaveText('not sure');
    await dialog.getByRole('button', {name: 'Next'}).click();
    await expect.poll(async () => ((await api.getEntry(id)) as IEntry).senses.map((s) => [s.gloss.en, s.definition.en])).toEqual([['added elsewhere', saved('not sure')]]);
  });

  test('and kept by Skip is shown to copy when somebody else filled that field since', async ({page}) => {
    const setTranslation = (text: string) => page.evaluate(async ([id, text]) => {
      const api = window.__PLAYWRIGHT_UTILS__.demoApi;
      const entry = (await api.getEntry(id))!;
      const [sense] = entry.senses;
      const translations = [{id: '22222222-2222-4222-8222-222222222222', text: {en: {spans: [{text, ws: 'en'}]}}}];
      const example = {id: '33333333-3333-4333-8333-333333333333', senseId: sense.id, sentence: {}, translations};
      await api.updateEntry(entry, {...entry, senses: [{...sense, exampleSentences: [example]}]});
    }, [ids[0], text]);
    await setTranslation('before');
    await page.evaluate(() => {
      history.pushState({}, '', '/testing/project-view/tasks?taskId=example-sentence-seh');
      window.dispatchEvent(new PopStateEvent('popstate'));
    });
    await expect(page.getByText('Example sentence').first()).toBeVisible();
    const dialog = page.getByRole('dialog');
    const translation = dialog.locator('[data-field-id="translations"] .ProseMirror').first();
    // the list takes a moment to load what changed
    const openWith = (text: string) => expect(async () => {
      if (await dialog.isVisible()) await page.keyboard.press('Escape');
      await expect(dialog).toBeHidden();
      await page.getByRole('row', {name: '!!one'}).click();
      await expect(translation).toHaveText(text, {timeout: 1000});
    }).toPass();
    await openWith('before');
    await translation.fill('mine');
    await dialog.getByRole('button', {name: 'Skip'}).click();
    await expect(dialog.getByText('!!two')).toBeVisible();
    await page.keyboard.press('Escape');
    await expect(dialog).toBeHidden();
    await setTranslation('theirs');
    await page.waitForTimeout(1000); // the list has loaded it by now
    await openWith('theirs');
    await expect(page.locator('[data-sonner-toast]').filter({hasText: 'were not saved'})).toContainText('mine');
  });

  test('is saved by Next when the connection is back', async ({page}) => {
    const field = await open(page, '!!one');
    await field.pressSequentially('offline');
    await connection(page, 'lost');
    await page.getByRole('dialog').getByRole('button', {name: 'Next'}).click();
    await expect(page.getByRole('dialog').getByText('!!two')).toBeVisible();
    await expect(page.getByRole('dialog').getByRole('alert')).toContainText('Not saved yet');
    expect(await definition(page, 0)).toBeUndefined();
    await connection(page, 'restored');
    await expect.poll(() => definition(page, 0)).toEqual(saved('offline'));
  });
});

test.describe('A half-filled new word', () => {
  let projectPage: DemoProjectPage;
  let dialog: Locator;
  let form: Locator;
  let gloss: Locator;

  test.beforeEach(async ({page}) => {
    projectPage = new DemoProjectPage(page);
    await projectPage.goto();
    dialog = page.getByRole('dialog');
    form = dialog.locator('[data-field-id="lexemeForm"] input').first();
    gloss = dialog.locator('[data-field-id="gloss"] input').first();
  });

  async function openDialog(search = '') {
    await projectPage.entriesList.filterByText(search);
    if (search) await projectPage.page.getByText('Add to dictionary').or(projectPage.page.getByRole('button', {name: /^Create /})).first().click();
    else await projectPage.page.getByRole('button', {name: /new (word|entry)/i}).first().click();
    await expect(form).toBeVisible();
  }

  /** Adding a word takes until 'test-create'. */
  function holdNextWord(page: Page) {
    return page.evaluate(() => {
      const api = window.__PLAYWRIGHT_UTILS__.demoApi;
      const createEntry = api.createEntry.bind(api);
      api.createEntry = async (...args) => {
        document.body.dataset.creating = 'true';
        await new Promise<void>((resolve) => window.addEventListener('test-create', () => resolve(), {once: true}));
        return createEntry(...args);
      };
    });
  }

  for (const [way, leave] of Object.entries(waysOut)) {
    test(`is there again after ${way}`, async () => {
      await openDialog();
      await form.fill('zzunfinished');
      await gloss.fill('half');
      await leave(dialog);
      await expect(dialog).toBeHidden();
      await openDialog();
      await expect(form).toHaveValue('zzunfinished');
      await expect(gloss).toHaveValue('half');
      await expect(dialog.getByRole('status')).toContainText('Continuing your unfinished word');
      await expect(form).toBeFocused();

      await dialog.getByRole('button', {name: 'Discard and start new'}).click();
      await expect(form).toHaveValue('');
      await expect(form).toBeFocused();
      await expect(gloss).toHaveValue('');
      await expect(dialog.getByRole('status')).toBeHidden();
    });
  }

  test('is there again after a reload, and gone once it is added', async ({page}) => {
    await openDialog();
    await form.fill('zzunfinished');
    await page.reload();
    await projectPage.waitFor();
    await openDialog();
    await expect(form).toHaveValue('zzunfinished');
    await dialog.getByRole('button', {name: /add (word|entry)/i}).click();
    await expect(dialog).toBeHidden();
    await openDialog();
    await expect(form).toHaveValue('');
  });

  test('is gone after Cancel', async () => {
    await openDialog();
    await form.fill('zzunfinished');
    await dialog.getByRole('button', {name: 'Cancel'}).click();
    await expect(dialog).toBeHidden();
    await openDialog();
    await expect(form).toHaveValue('');
  });

  test('does not replace the text searched for, but is offered', async ({page}) => {
    await openDialog();
    await form.fill('zzunfinished');
    await page.keyboard.press('Escape');
    await expect(dialog).toBeHidden();

    await openDialog('zzother');
    await expect(form).toHaveValue('zzother');
    await gloss.fill('of the other');
    await dialog.getByRole('button', {name: 'Continue'}).click();
    await expect(form).toHaveValue('zzunfinished');
    await expect(gloss).toHaveValue('');
    await dialog.getByRole('button', {name: 'Cancel'}).click();
    await expect(dialog).toBeHidden();

    // what was typed for the other word isn't lost either
    await openDialog('zzother');
    await expect(gloss).toHaveValue('of the other');
  });

  test('that another window added a copy of is added as a new word', async ({page}) => {
    await openDialog();
    await form.fill('zzcopied');
    await page.keyboard.press('Escape');
    await expect(dialog).toBeHidden();
    // a new window starts with a copy of the session storage
    const copy = await page.evaluate(async () => {
      const key = Object.keys(sessionStorage).find((key) => key.startsWith('draft-new-entry'))!;
      const [[, {entry, sense}]] = JSON.parse(sessionStorage.getItem(key)!) as [[string, {entry: IEntry, sense: IEntry['senses'][0]}]];
      return window.__PLAYWRIGHT_UTILS__.demoApi.createEntry(
        {...entry, senses: [{...sense, gloss: {en: 'by the other window'}}]}, {includeComplexFormsAndComponents: true, autoAddMainPublication: false});
    });
    await openDialog();
    await gloss.fill('by this window');
    await dialog.getByRole('button', {name: /add (word|entry)/i}).click();
    await expect(dialog).toBeHidden();
    const words = await page.evaluate(() => window.__PLAYWRIGHT_UTILS__.demoApi.searchEntries('zzcopied'));
    expect(words.map((w) => w.senses[0].gloss.en).sort()).toEqual(['by the other window', 'by this window']);
    const added = words.find((w) => w.id !== copy.id)!;
    expect(added.senses[0]).toMatchObject({entryId: added.id});
    expect(added.senses[0].id).not.toBe(copy.senses[0].id);
  });

  test('is found again by its search text, also when another one is newer', async ({page}) => {
    for (const word of ['zzaaa', 'zzbbb']) {
      await openDialog(word);
      await gloss.fill(`of ${word}`);
      await page.keyboard.press('Escape');
      await expect(dialog).toBeHidden();
    }
    await openDialog('zzaaa');
    await expect(gloss).toHaveValue('of zzaaa');
  });

  test('does not get back a publication that was removed', async ({page}) => {
    await openDialog();
    await form.fill('zzunpublished');
    await page.keyboard.press('Escape');
    await expect(dialog).toBeHidden();
    // a default view doesn't show the field
    await page.evaluate(() => {
      const key = Object.keys(sessionStorage).find((key) => key.startsWith('draft-new-entry'))!;
      sessionStorage.setItem(key, sessionStorage.getItem(key)!.replace(/"publishIn":\[\{.*?\}\]/, '"publishIn":[]'));
    });
    await page.reload();
    await page.waitForFunction(() => window.__PLAYWRIGHT_UTILS__?.demoApi);
    await openDialog();
    await expect(form).toHaveValue('zzunpublished');
    await dialog.getByRole('button', {name: /add (word|entry)/i}).click();
    await expect(dialog).toBeHidden();
    const words = await page.evaluate(() => window.__PLAYWRIGHT_UTILS__.demoApi.searchEntries('zzunpublished'));
    expect(words.map((w) => w.publishIn)).toEqual([[]]);
  });

  test('keeps the morph type that was picked', async ({page}) => {
    await page.evaluate(() => window.__PLAYWRIGHT_UTILS__.addCustomView({
      id: crypto.randomUUID(), name: 'Classic', base: 'FieldWorks' as never,
      entryFields: [{fieldId: 'lexemeForm'}, {fieldId: 'morphType'}], senseFields: [{fieldId: 'gloss'}], exampleFields: [],
    }));
    await page.getByRole('button').filter({has: page.locator('.i-mdi-layers')}).first().click();
    await page.getByRole('radio', {name: /^Classic/}).click();
    await page.keyboard.press('Escape');
    await openDialog();
    await form.fill('zzroot');
    const morphType = dialog.locator('[data-field-id="morphType"]').getByRole('combobox');
    await morphType.click();
    await page.getByRole('option', {name: 'root', exact: true}).click();
    await expect(morphType).toContainText('root');
    await page.keyboard.press('Escape');
    await expect(dialog).toBeHidden();
    await openDialog();
    await expect(form).toHaveValue('zzroot');
    await page.waitForTimeout(800); // longer than the pause after which the type follows the form
    await expect(morphType).toContainText('root');
  });

  test('that was added after all does not undo what happened to the word since', async ({page}) => {
    await page.evaluate(() => {
      const api = window.__PLAYWRIGHT_UTILS__.demoApi;
      const createEntry = api.createEntry.bind(api);
      api.createEntry = async (...args) => {
        api.createEntry = createEntry;
        await createEntry(...args);
        return new Promise(() => {});
      };
      // like the backend, save only what differs
      const updateEntry = api.updateEntry.bind(api);
      api.updateEntry = async (before, after) => {
        const current = (await api.getEntry(after.id))!;
        const changed = Object.entries(after).filter(([key, value]) => JSON.stringify(before[key as never]) !== JSON.stringify(value));
        return updateEntry(current, {...current, ...Object.fromEntries(changed)});
      };
    });
    await openDialog('zzarrived');
    const add = dialog.getByRole('button', {name: /add (word|entry)/i});
    await add.click();
    const words = () => page.evaluate(() => window.__PLAYWRIGHT_UTILS__.demoApi.searchEntries('zzarrived'));
    await expect.poll(async () => (await words()).length).toBe(1);
    await connection(page, 'lost');
    await expect(dialog.getByText('may not have been added')).toBeVisible();
    await page.keyboard.press('Escape');
    await connection(page, 'restored');
    const [word] = await words();
    await page.evaluate(async (word) => {
      await window.__PLAYWRIGHT_UTILS__.demoApi.updateEntry(word, {...word, citationForm: {seh: 'since'}});
    }, word);
    await openDialog();
    await gloss.fill('typed later');
    await add.click();
    await expect(dialog).toBeHidden();
    await expect.poll(async () => (await words()).map((w) => [w.citationForm.seh, w.senses[0].gloss.en])).toEqual([['since', 'typed later']]);
  });

  test('opened again while it is being added is not closed or lost by that', async ({page}) => {
    await holdNextWord(page);
    await openDialog();
    await form.fill('zzslow');
    await dialog.getByRole('button', {name: /add (word|entry)/i}).click();
    await page.waitForTimeout(300);
    await page.keyboard.press('Escape');
    await expect(dialog).toBeHidden();
    await openDialog();
    await expect(form).toHaveValue('');
    await form.fill('zznext');
    await page.evaluate(() => window.dispatchEvent(new Event('test-create')));
    await expect.poll(() => page.evaluate(() => window.__PLAYWRIGHT_UTILS__.demoApi.countEntries('zzslow'))).toBe(1);
    await page.waitForTimeout(300);
    await expect(form).toHaveValue('zznext');
  });

  /** Types on while the word is added, the dialog closes and the word opens. */
  async function typeOverTheClosing(page: Page) {
    const opened = page.locator('h2[title="zzslow"]');
    await page.keyboard.type('some ');
    await page.evaluate(() => window.dispatchEvent(new Event('test-create')));
    while (!(await opened.isVisible()) || await dialog.isVisible()) await page.keyboard.type('letters ');
    await page.keyboard.type('and more of them', {delay: 30});
    await expect(page.locator('[data-field-id="lexemeForm"] input').first()).toHaveValue('zzslow');
  }

  test('does not get the letters that are typed while the dialog closes', async ({page}) => {
    await holdNextWord(page);
    await openDialog();
    await form.fill('zzslow');
    await page.keyboard.press('Enter');
    await gloss.click();
    await typeOverTheClosing(page);
    await expect(page.getByRole('group', {name: 'zzslow'})).toBeFocused();
    // the spaces didn't scroll the new word away
    expect(await page.locator('[data-slot="scroll-area-viewport"]', {has: page.locator('[data-field-id="lexemeForm"]')}).evaluate((e) => [e.scrollTop, e.scrollHeight > e.clientHeight])).toEqual([0, true]);
    // another window has the focus for a while
    await page.evaluate(() => document.activeElement!.dispatchEvent(new FocusEvent('blur')));
    await expect(page.getByRole('group', {name: 'zzslow'})).toBeFocused();
    await page.keyboard.press('Tab');
    await expect(page.locator('[data-field-id="lexemeForm"] input').first()).toBeFocused();
    expect(await page.evaluate(() => window.__PLAYWRIGHT_UTILS__.demoApi.searchEntries('zzslow').then((words) => words.map((w) => w.lexemeForm.seh)))).toEqual(['zzslow']);
  });

  test('opens in its first field again from the list, once another word was open', async ({page}) => {
    await openDialog();
    await form.fill('zzagain');
    await page.keyboard.press('Enter');
    const word = page.getByRole('group', {name: 'zzagain'});
    await expect(word).toBeFocused();
    await page.keyboard.press('Tab');
    // Beside a field is nothing that takes the focus
    await page.locator('[data-field-id="lexemeForm"]').first().evaluate((e) => e.parentElement!.setAttribute('data-test-word', ''));
    await page.locator('[data-test-word]').click({position: {x: 1, y: 1}});
    await expect(page.locator('body')).toBeFocused();

    const {entryRows, searchInput} = projectPage.entriesList;
    const field = page.locator('[data-field-id="lexemeForm"] input').first();
    const added = entryRows.filter({hasText: 'zzagain'});
    await added.click(); // it is open already
    await entryRows.filter({hasNotText: 'zzagain'}).first().click();
    await expect(field).not.toHaveValue('zzagain');
    await searchInput.fill('zzagain');
    await added.first().click();
    await expect(field).toHaveValue('zzagain');
    await expect(field).toBeFocused();
  });

  test('opens in its first field again after another page', async ({page}) => {
    await openDialog();
    await form.fill('zzagain');
    await page.keyboard.press('Enter');
    await expect(page.getByRole('group', {name: 'zzagain'})).toBeFocused();
    await page.getByRole('button', {name: 'Dashboard'}).click();
    await page.getByRole('button', {name: 'Browse'}).click();
    // It is still selected, so it opens by itself
    const field = page.locator('[data-field-id="lexemeForm"] input').first();
    await expect(field).toHaveValue('zzagain');
    await expect(field).toBeFocused();
  });

  test('does not change the word whose field had the focus before the dialog', async ({page}) => {
    await projectPage.entriesList.entryRows.nth(1).click();
    const field = page.locator('[data-field-id="lexemeForm"] input').first();
    await field.focus();
    const word = await field.inputValue();
    // the next word takes a while to load, so its field is still on the screen
    await holdNextWord(page);
    await page.evaluate(() => {
      const api = window.__PLAYWRIGHT_UTILS__.demoApi;
      const getEntry = api.getEntry.bind(api);
      api.getEntry = async (id) => { await new Promise((resolve) => setTimeout(resolve, 700)); return getEntry(id); };
    });
    await page.keyboard.press('ControlOrMeta+e');
    await expect(form).toBeFocused();
    await form.fill('zzslow');
    await page.keyboard.press('Enter');
    await gloss.click();
    await typeOverTheClosing(page);
    expect(await page.evaluate((word) => window.__PLAYWRIGHT_UTILS__.demoApi.searchEntries(word).then((words) => words.filter((w) => w.lexemeForm.seh === word).length), word)).toBeGreaterThan(0);
  });

  test('leaves the focus where the user went while it was being opened', async ({page}) => {
    await holdNextWord(page);
    await page.evaluate(() => {
      const api = window.__PLAYWRIGHT_UTILS__.demoApi;
      const getEntry = api.getEntry.bind(api);
      api.getEntry = async (id) => { await new Promise((resolve) => setTimeout(resolve, 1000)); return getEntry(id); };
    });
    await openDialog();
    await form.fill('zzslow');
    await page.keyboard.press('Enter');
    await page.waitForTimeout(300);
    await page.evaluate(() => window.dispatchEvent(new Event('test-create')));
    await expect(dialog).toBeHidden();
    const search = page.locator('input.real-input').first();
    await search.click();
    await expect(page.locator('[data-field-id="lexemeForm"] input').first()).toHaveValue('zzslow');
    await expect(search).toBeFocused();
  });

  for (const isClosed of [false, true]) {
    test(`gets what was typed while it was being added${isClosed ? ' before closing' : ''}`, async ({page}) => {
      await holdNextWord(page);
      await openDialog();
      await form.fill('zzslow');
      await page.keyboard.press('Enter');
      await page.waitForTimeout(300);
      await gloss.click();
      await page.keyboard.type('typed meanwhile');
      await dialog.locator('[data-field-id="definition"] .ProseMirror').first().click();
      await page.keyboard.type('this too');
      if (isClosed) {
        await page.keyboard.press('Escape');
        await expect(dialog).toBeHidden();
      }
      await page.evaluate(() => window.dispatchEvent(new Event('test-create')));
      await expect(dialog).toBeHidden();
      await expect.poll(async () => {
        const words = await page.evaluate(() => window.__PLAYWRIGHT_UTILS__.demoApi.searchEntries('zzslow'));
        return words.map((w) => [w.lexemeForm.seh, w.senses.map((s) => [s.gloss.en, s.definition.en])]);
      }).toEqual([['zzslow', [['typed meanwhile', {spans: [expect.objectContaining({text: 'this too', ws: 'en'})]}]]]]);
    });
  }

  for (const isClosed of [false, true]) {
    for (const [change, typed, later, stored] of [
      ['a longer suffix', '-zzed', '-zzeds', ['zzeds', 'Suffix']],
      ['a word that became a suffix', 'zzed', '-zzed', ['zzed', 'Suffix']],
      ['no word anymore', '-zzed', '', ['zzed', 'Suffix']],
    ] as const) {
      test(`that was changed while it was being added to ${change} is stored right${isClosed ? ' after closing' : ''}`, async ({page}) => {
        await holdNextWord(page);
        await openDialog();
        await form.fill(typed);
        const isCreating = page.locator('body[data-creating]');
        await expect(async () => { // the first time only shows the morph type of a suffix
          await form.press('Enter');
          await expect(isCreating).toBeAttached({timeout: 500});
        }).toPass();
        await form.fill(later);
        await gloss.fill('typed meanwhile');
        if (isClosed) await page.keyboard.press('Escape');
        await page.evaluate(() => window.dispatchEvent(new Event('test-create')));
        await expect(dialog).toBeHidden();
        await expect.poll(async () => {
          const words = await page.evaluate(() => window.__PLAYWRIGHT_UTILS__.demoApi.searchEntries('zzed'));
          return words.map((w) => [w.lexemeForm.seh, w.morphType, w.senses.map((s) => s.gloss.en)]);
        }).toEqual([[...stored, ['typed meanwhile']]]);
      });
    }
  }

  test('that was changed while it was being added is picked as it is now', async ({page}) => {
    await page.evaluate(() => window.__PLAYWRIGHT_UTILS__.addCustomView({
      id: crypto.randomUUID(), name: 'Components', base: 'FwLite' as never,
      entryFields: [{fieldId: 'lexemeForm'}, {fieldId: 'components'}], senseFields: [{fieldId: 'gloss'}], exampleFields: [],
    }));
    await page.getByRole('button').filter({has: page.locator('.i-mdi-layers')}).first().click();
    await page.getByRole('radio', {name: /^Components/}).click();
    await page.keyboard.press('Escape');
    await projectPage.entriesList.entryRows.first().click();
    await page.getByRole('button', {name: 'Component'}).click();
    const picker = dialog.first();
    await picker.getByPlaceholder(/Find/).fill('zzpicked');
    await picker.getByRole('button', {name: /^(add )?new word$/i}).click();
    const newWord = page.getByRole('dialog', {name: 'New Word'});
    await holdNextWord(page);
    await newWord.getByRole('button', {name: 'Add word'}).click();
    await expect(page.locator('body[data-creating]')).toBeAttached();
    await form.fill('zzpicked later');
    await page.evaluate(() => window.dispatchEvent(new Event('test-create')));
    await expect(newWord).toBeHidden();
    await expect(picker.getByRole('row', {name: 'zzpicked later'})).toBeVisible();
  });

  test('keeps the last state of every word, whatever happens while it is being added', async ({page}) => {
    test.slow(); // 15 words
    let seed = 390;
    const pick = <T>(options: readonly T[]): T => {
      seed = (seed * 48271) % 2147483647;
      return options[seed % options.length];
    };
    await page.evaluate(() => {
      const api = window.__PLAYWRIGHT_UTILS__.demoApi;
      const createEntry = api.createEntry.bind(api);
      api.createEntry = async (...args) => {
        document.body.dataset.creating = 'true';
        const outcome = await new Promise((resolve) => window.addEventListener('test-create', (e) => resolve((e as CustomEvent).detail), {once: true}));
        delete document.body.dataset.creating;
        if (outcome === 'refused') throw new Error('refused');
        if (outcome === 'not arrived') return new Promise(() => {});
        const added = await createEntry(...args);
        return outcome === 'answer lost' ? new Promise(() => {}) : added;
      };
    });
    const isCreating = page.locator('body[data-creating]');
    const settle = (outcome: string) => page.evaluate((detail) => window.dispatchEvent(new CustomEvent('test-create', {detail})), outcome);
    const definition = dialog.locator('[data-field-id="definition"] .ProseMirror').first();
    const citation = dialog.locator('[data-field-id="citationForm"] input').first();
    const add = async () => {
      await expect(async () => { // the first time only shows the morph type of an affix
        if (await form.isVisible()) await form.press('Enter', {timeout: 500});
        await expect(isCreating.or(page.locator('body:not(:has([role=dialog]))'))).toBeAttached({timeout: 500});
      }).toPass();
    };

    const outcomes = ['added', 'closed', 'cancelled', 'refused', 'not arrived', 'answer lost'] as const;
    const seen = new Set<string>();
    for (let i = 0; i < 15; i++) {
      const word = `zzrandom${String.fromCharCode(97 + i)}`;
      const typed = {form: word, type: 'Stem', citation: '', senses: [['', '']]};
      const steps: string[] = [];
      const edit = async () => {
        const step = pick(['form', 'marker', 'citation', 'gloss', 'definition', 'emptied gloss', 'sense', 'nothing']);
        steps.push(step);
        const text = `${step} ${steps.length}`;
        if (step === 'form' || step === 'marker') {
          typed.form = word + 'x'.repeat(steps.length);
          typed.type = step === 'marker' ? 'Suffix' : 'Stem';
          await form.fill((step === 'marker' ? '-' : '') + typed.form);
        } else if (step === 'citation') {
          await citation.fill((typed.citation = text));
        } else if (step === 'sense') {
          // not a real click, as the message about a refused word can cover the button
          const button = typed.senses.length ? dialog.locator('button:has(.i-mdi-trash-can)') : dialog.getByRole('button', {name: /add (meaning|sense)/i});
          await button.dispatchEvent('click');
          typed.senses = typed.senses.length ? [] : [['', '']];
        } else if (step !== 'nothing' && typed.senses.length) {
          if (step === 'definition') await definition.fill((typed.senses[0][1] = text));
          else await gloss.fill((typed.senses[0][0] = step === 'gloss' ? text : ''));
        }
      };

      await openDialog();
      await form.fill(word);
      await edit();
      await add();
      await edit();
      await edit();
      let expected = structuredClone(typed);
      const outcome = pick(outcomes);
      seen.add(outcome);
      steps.push(outcome);
      if (outcome === 'closed') {
        await page.keyboard.press('Escape');
        await expect(dialog).toBeHidden();
      }
      if (outcome === 'cancelled') {
        const sent = await page.evaluate(() => {
          const key = Object.keys(sessionStorage).find((key) => key.startsWith('draft-new-entry'))!;
          return (JSON.parse(sessionStorage.getItem(key)!) as [string, {sent: IEntry}][])[0][1].sent;
        });
        expected = summary(sent);
        await dialog.getByRole('button', {name: 'Cancel'}).dispatchEvent('click');
      }
      await settle(outcome);
      if (['refused', 'not arrived', 'answer lost'].includes(outcome)) {
        await expect(isCreating).not.toBeAttached();
        if (outcome !== 'refused') {
          await connection(page, 'lost');
          await expect(dialog.getByText('may not have been added')).toBeVisible();
          await connection(page, 'restored');
        }
        await edit();
        await add();
        if (outcome !== 'answer lost') {
          await edit();
          await settle('added');
        }
        expected = structuredClone(typed);
      }
      await expect(dialog).toBeHidden();
      await expect.poll(async () => (await page.evaluate((word) => window.__PLAYWRIGHT_UTILS__.demoApi.searchEntries(word), word)).map(summary),
        `${word}: ${steps.join(', ')}`).toEqual([expected]);
    }
    expect(seen.size).toBe(outcomes.length);

    function summary(entry: IEntry) {
      return {
        form: entry.lexemeForm.seh, type: entry.morphType as string, citation: entry.citationForm.seh ?? '',
        senses: entry.senses.map((s) => [s.gloss.en ?? '', s.definition.en?.spans.map((span) => span.text).join('') ?? '']),
      };
    }
  });

  test('only opened with a search text is not kept', async ({page}) => {
    await openDialog('-zzother');
    await page.waitForTimeout(800); // by now the morph type follows the marker
    await page.keyboard.press('Escape');
    await expect(dialog).toBeHidden();
    await openDialog();
    await expect(form).toHaveValue('');
  });

  test('is not added twice when the answer got lost', async ({page}) => {
    await page.evaluate(() => {
      const api = window.__PLAYWRIGHT_UTILS__.demoApi;
      const createEntry = api.createEntry.bind(api);
      api.createEntry = async (...args) => {
        api.createEntry = createEntry;
        await createEntry(...args);
        return new Promise(() => {});
      };
    });
    await openDialog();
    await form.fill('zzunanswered');
    const add = dialog.getByRole('button', {name: /add (word|entry)/i});
    await add.click();
    await expect.poll(() => page.evaluate(() => window.__PLAYWRIGHT_UTILS__.demoApi.countEntries('zzunanswered'))).toBe(1);
    await connection(page, 'lost');
    await expect(form).toHaveValue('zzunanswered');
    await connection(page, 'restored');
    await gloss.fill('added later');
    await add.click();
    await expect(dialog).toBeHidden();
    const found = await page.evaluate(() => window.__PLAYWRIGHT_UTILS__.demoApi.searchEntries('zzunanswered'));
    expect(found.map((e) => e.senses[0].gloss)).toEqual([expect.objectContaining({en: 'added later'})]);
  });
});

test('a half-filled new meaning is there again after Escape, for its own word only', async ({page}) => {
  const projectPage = new DemoProjectPage(page);
  await projectPage.goto();
  const first = await projectPage.api.getEntryAtIndex(15);
  const other = await projectPage.api.getEntryAtIndex(30);
  const dialog = page.getByRole('dialog');
  const gloss = dialog.locator('[data-field-id="gloss"] input').first();

  await projectPage.selectEntryByFilter(first.headword);
  await projectPage.entryView.addSenseButton.click();
  await gloss.fill('half');
  await page.keyboard.press('Escape');
  await expect(dialog).toBeHidden();

  await projectPage.selectEntryByFilter(other.headword);
  await projectPage.entryView.addSenseButton.click();
  await expect(gloss).toHaveValue('');
  await dialog.getByRole('button', {name: 'Cancel'}).click();
  await expect(dialog).toBeHidden();

  await projectPage.selectEntryByFilter(first.headword);
  await projectPage.entryView.addSenseButton.click();
  await expect(gloss).toHaveValue('half');
  await dialog.getByRole('button', {name: /add (sense|meaning)/i}).click();
  await expect(dialog).toBeHidden();
  await expect.poll(() => projectPage.api.getEntrySenseCount(first.entryId)).toBe(first.senseCount + 1);
  await projectPage.entryView.addSenseButton.click();
  await expect(gloss).toHaveValue('');
});

for (const [what, fieldId] of [['meaning', 'gloss'], ['example', 'sentence']]) {
  test(`a half-filled new ${what} is there again when a narrower window left no room for its word`, async ({page}) => {
    await page.setViewportSize({width: 400, height: 800});
    const projectPage = new DemoProjectPage(page);
    await projectPage.goto();
    // On a phone, the word stays selected when the list is back. Beside the list it is shown again, but it doesn't count as open.
    await projectPage.entriesList.entryRows.first().click();
    const add = what === 'meaning' ? projectPage.entryView.addSenseButton : page.getByRole('button', {name: /^Add example$/i}).first();
    const word = page.locator('[data-field-id="lexemeForm"] input').first();
    await expect(word).toBeVisible();
    await page.locator('button:has(.i-mdi-close)').first().click();
    await expect(word).toBeHidden();
    await page.setViewportSize({width: 1280, height: 800});
    await add.click();
    const field = page.getByRole('dialog').locator(`[data-field-id="${fieldId}"] :is(input, [contenteditable="true"])`).first();
    await field.click();
    await page.keyboard.type('half');
    await page.setViewportSize({width: 400, height: 800});
    await expect(page.getByRole('dialog')).toHaveCount(0);
    await page.setViewportSize({width: 1280, height: 800});
    await add.click();
    await expect(async () => expect(await field.evaluate((e: HTMLInputElement) => e.value ?? e.textContent)).toBe('half')).toPass({timeout: 3000});
  });
}

test('a new meaning that another window added a copy of is not added again', async ({page}) => {
  const projectPage = new DemoProjectPage(page);
  await projectPage.goto();
  const {entryId, headword, senseCount} = await projectPage.api.getEntryAtIndex(15);
  const dialog = page.getByRole('dialog');
  const gloss = dialog.locator('[data-field-id="gloss"] input').first();
  await projectPage.selectEntryByFilter(headword);
  await projectPage.entryView.addSenseButton.click();
  await gloss.fill('copied');
  await page.keyboard.press('Escape');
  await expect(dialog).toBeHidden();
  await page.evaluate(async (entryId) => {
    const key = Object.keys(sessionStorage).find((key) => key.startsWith('draft-new-object'))!;
    const [[, sense]] = JSON.parse(sessionStorage.getItem(key)!) as [[string, IEntry['senses'][0]]];
    const api = window.__PLAYWRIGHT_UTILS__.demoApi;
    const entry = (await api.getEntry(entryId))!;
    await api.updateEntry(entry, {...entry, senses: [...entry.senses, sense]});
  }, entryId);
  await expect(page.locator('[data-field-id="gloss"]')).toHaveCount(senseCount + 1);
  await projectPage.entryView.addSenseButton.click();
  await expect(gloss).toHaveValue('');
});

test.describe('A half-written comment', () => {
  let projectPage: DemoProjectPage;
  let first: {entryId: string; headword: string};
  let other: {entryId: string; headword: string};
  let newComment: Locator;

  test.beforeEach(async ({page}) => {
    projectPage = new DemoProjectPage(page);
    await projectPage.goto();
    await page.evaluate(() => window.__PLAYWRIGHT_UTILS__.enableComments());
    first = await projectPage.api.getEntryAtIndex(15);
    other = await projectPage.api.getEntryAtIndex(30);
    newComment = page.getByPlaceholder('Start a conversation...');
    await projectPage.selectEntryByFilter(first.headword);
    await page.getByRole('button', {name: /^Comments/}).click();
  });

  const startButton = () => projectPage.page.getByRole('button', {name: 'Start a conversation'}).first();
  const send = () => projectPage.page.getByRole('button', {name: 'Comment', exact: true});
  const threads = (entryId: string) => projectPage.page.evaluate(async (id) => {
    const threads = await window.__PLAYWRIGHT_UTILS__.demoApi.getCommentThreads('Entry' as never, id, true);
    return threads.map((t) => t.comments!.map((c) => c.text));
  }, entryId);

  test('stays with its word', async ({page}) => {
    await startButton().click();
    await newComment.fill('about the first');
    await projectPage.selectEntryByFilter(other.headword);
    await expect(newComment).toBeHidden();
    await startButton().click();
    await newComment.fill('about the other');
    await send().click();
    await expect.poll(() => threads(other.entryId)).toEqual([['about the other']]);
    expect(await threads(first.entryId)).toEqual([]);

    await projectPage.selectEntryByFilter(first.headword);
    await expect(newComment).toHaveValue('about the first');
    await expect(newComment).not.toBeFocused();
    await page.reload();
    await page.waitForFunction(() => window.__PLAYWRIGHT_UTILS__?.demoApi);
    await page.evaluate(() => window.__PLAYWRIGHT_UTILS__.enableComments());
    await projectPage.selectEntryByFilter(first.headword);
    if (!await newComment.isVisible()) await page.getByRole('button', {name: /^Comments/}).click();
    await expect(newComment).toHaveValue('about the first');
    await send().click();
    await expect.poll(() => threads(first.entryId)).toEqual([['about the first']]);
    await expect(newComment).toBeHidden();
  });

  test('outlives closing the comments, but not Cancel', async ({page}) => {
    await startButton().click();
    await newComment.fill('half');
    const toggle = page.getByRole('button', {name: /^Comments/});
    await toggle.click();
    await expect(newComment).toBeHidden();
    await toggle.click();
    await expect(newComment).toHaveValue('half');
    await page.getByRole('button', {name: 'Cancel'}).click();
    await expect(newComment).toBeHidden();
    await startButton().click();
    await expect(newComment).toHaveValue('');
  });

  test('is posted once when the answer got lost, and can be sent again when it did not arrive', async ({page}) => {
    await page.evaluate(() => {
      const api = window.__PLAYWRIGHT_UTILS__.demoApi;
      const createCommentThread = api.createCommentThread.bind(api);
      let arrives = false;
      api.createCommentThread = async (...args) => {
        if (arrives) {
          api.createCommentThread = createCommentThread;
          await createCommentThread(...args);
        }
        arrives = true;
        return new Promise(() => {});
      };
    });
    await startButton().click();
    await newComment.fill('typed once');
    await send().click();
    await connection(page, 'lost');
    await expect(newComment).toBeEnabled();
    await expect(page.locator('[data-sonner-toast]').filter({hasText: 'Your comment may not have been sent'})).toBeVisible();
    await connection(page, 'restored');
    await expect(newComment).toHaveValue('typed once');

    await send().click();
    await expect.poll(() => threads(first.entryId)).toEqual([['typed once']]);
    await connection(page, 'lost');
    await connection(page, 'restored');
    await expect(newComment).toBeHidden();
    expect(await threads(first.entryId)).toEqual([['typed once']]);
  });

  test('changed after sending it becomes a change of the comment that arrived', async ({page}) => {
    await page.evaluate(() => {
      const api = window.__PLAYWRIGHT_UTILS__.demoApi;
      const createCommentThread = api.createCommentThread.bind(api);
      api.createCommentThread = async (...args) => {
        await createCommentThread(...args);
        return new Promise(() => {});
      };
    });
    await startButton().click();
    await newComment.fill('first try');
    await send().click();
    await expect.poll(() => threads(first.entryId)).toEqual([['first try']]);
    await connection(page, 'lost');
    await newComment.fill('second try');
    await connection(page, 'restored');
    await expect(newComment).toBeHidden();
    const edit = page.getByRole('textbox', {name: 'Edit comment'});
    await expect(edit).toHaveValue('second try');
    await page.getByRole('button', {name: 'Save'}).click();
    await expect.poll(() => threads(first.entryId)).toEqual([['second try']]);
  });

  test('to a conversation that fills a narrow panel is kept too', async ({page}) => {
    const errors = collectErrors(page);
    await page.setViewportSize({width: 1000, height: 720});
    await startButton().click();
    await newComment.fill('question');
    await send().click();
    await expect(newComment).toBeHidden();
    await page.getByText('question').first().click();
    const reply = page.getByPlaceholder('Reply...');
    await reply.fill('half a reply');
    await page.getByRole('button', {name: 'Back', exact: true}).click();
    await expect(reply).toBeHidden();
    await expect(page.getByText('Draft', {exact: true})).toBeVisible();
    await page.getByText('question').first().click();
    await expect(reply).toHaveValue('half a reply');
    await page.getByRole('button', {name: 'Reply', exact: true}).click();
    await expect.poll(() => threads(first.entryId)).toEqual([['question', 'half a reply']]);
    await expect(reply).toHaveValue('');
    expect(errors).toEqual([]);
  });

  test('is not shown to the next user', async ({page}) => {
    await startButton().click();
    await newComment.fill('mine');
    async function reopenAs(userId?: string) {
      await page.reload();
      await page.waitForFunction(() => window.__PLAYWRIGHT_UTILS__?.demoApi);
      await page.evaluate((userId) => window.__PLAYWRIGHT_UTILS__.enableComments(userId), userId);
      await projectPage.selectEntryByFilter(first.headword);
      if (!await startButton().isVisible()) await page.getByRole('button', {name: /^Comments/}).click();
      await expect(startButton()).toBeVisible();
    }
    await reopenAs('someone-else');
    await expect(newComment).toBeHidden();
    await reopenAs();
    await expect(newComment).toHaveValue('mine');
  });

  test('changed with an accent is not left as a draft when only the answer got lost', async ({page}) => {
    await startButton().click();
    await newComment.fill('question');
    await send().click();
    await expect.poll(() => threads(first.entryId)).toEqual([['question']]);
    await page.evaluate(() => {
      const api = window.__PLAYWRIGHT_UTILS__.demoApi;
      const editUserComment = api.editUserComment.bind(api);
      api.editUserComment = async (id, text) => {
        await editUserComment(id, text.normalize('NFD')); // like the backend
        return new Promise(() => {});
      };
    });
    if (!await page.getByPlaceholder('Reply...').isVisible()) await page.getByText('question').click();
    await page.getByRole('button', {name: 'Edit', exact: true}).click();
    const edit = page.getByRole('textbox', {name: 'Edit comment'});
    await edit.fill('caf\u00e9?');
    await page.getByRole('button', {name: 'Save'}).click();
    await expect.poll(() => threads(first.entryId)).toEqual([['cafe\u0301?']]);
    await connection(page, 'lost');
    await expect(edit).toBeEnabled();
    await connection(page, 'restored');
    await expect(edit).toBeHidden();
  });

  test('can be emptied and written anew after coming back to it', async ({page}) => {
    await startButton().click();
    await newComment.fill('half');
    const toggle = page.getByRole('button', {name: /^Comments/});
    await toggle.click();
    await expect(newComment).toBeHidden();
    await toggle.click();
    await newComment.fill('');
    await newComment.pressSequentially('anew');
    await expect(newComment).toHaveValue('anew');
  });

  test('replies and changed comments are kept too', async ({page}) => {
    await startButton().click();
    await newComment.fill('question');
    await send().click();
    await expect(newComment).toBeHidden();
    const reply = page.getByPlaceholder('Reply...');
    if (!await reply.isVisible()) await page.getByText('question').click();
    await reply.fill('half a reply');
    await page.keyboard.press('Escape');
    await expect(reply).toHaveValue('half a reply');
    await page.getByRole('button', {name: 'Edit', exact: true}).click();
    const edit = page.getByRole('textbox', {name: 'Edit comment'});
    await expect(edit).toHaveValue('question');
    await edit.fill('better quest');

    await projectPage.selectEntryByFilter(other.headword);
    await expect(edit).toBeHidden();
    await projectPage.selectEntryByFilter(first.headword);
    await expect(edit).toHaveValue('better quest');
    await page.getByRole('button', {name: /^Comments/}).click();
    await expect(edit).toBeHidden();
    await page.getByRole('button', {name: /^Comments/}).click();
    await expect(page.getByText('Draft', {exact: true})).toBeVisible();
    await page.getByText('question').click();
    await expect(reply).toHaveValue('half a reply');
    await expect(edit).toHaveValue('better quest');
    await page.getByRole('button', {name: 'Save'}).click();
    await expect(edit).toBeHidden();
    await page.getByRole('button', {name: 'Reply', exact: true}).click();
    await expect.poll(() => threads(first.entryId)).toEqual([['better quest', 'half a reply']]);
    await expect(reply).toHaveValue('');
  });

  test.describe('on a comment that is also changed on another device', () => {
    const [threadId, commentId] = ['d0000000-0000-4000-8000-000000000001', 'd0000000-0000-4000-8000-000000000002'];
    const edit = () => projectPage.page.getByRole('textbox', {name: 'Edit comment'});
    const note = () => projectPage.page.getByRole('status').filter({hasText: 'also changed somewhere else'});
    const save = () => projectPage.page.getByRole('button', {name: 'Save', exact: true});

    const openThread = () => projectPage.page.locator(`[data-thread-id="${threadId}"] button`).first().click();

    const create = (text: string) => projectPage.page.evaluate(async ({subjectId, threadId, commentId, text}) => {
      const now = new Date().toISOString();
      await window.__PLAYWRIGHT_UTILS__.demoApi.createCommentThread(
        {id: threadId, subjectId, subjectType: 'Entry' as never, status: 'Open' as never, createdAt: now, updatedAt: now},
        {id: commentId, commentThreadId: threadId, text, createdAt: now, updatedAt: now});
    }, {subjectId: first.entryId, threadId, commentId, text});

    /** Without `isKnown` the page doesn't hear of it. */
    const change = (text: string | undefined, isKnown = true) => projectPage.page.evaluate(async ({commentId, text, isKnown}) => {
      const api = window.__PLAYWRIGHT_UTILS__.demoApi;
      if (text === undefined) await api.deleteUserComment(commentId);
      else await api.editUserComment(commentId, text);
      if (isKnown) await api.markCommentsUnread([]);
    }, {commentId, text, isKnown});

    async function startEdit(text: string) {
      await create('old');
      await change('old');
      await openThread();
      await projectPage.page.getByRole('button', {name: 'Edit', exact: true}).click();
      await edit().fill(text);
    }

    async function restart(commentNow?: string) {
      const {page} = projectPage;
      await page.reload();
      await page.waitForFunction(() => window.__PLAYWRIGHT_UTILS__?.demoApi);
      await page.evaluate(() => window.__PLAYWRIGHT_UTILS__.enableComments());
      if (commentNow !== undefined) await create(commentNow);
      await projectPage.selectEntryByFilter(first.headword);
      if (!await startButton().isVisible()) await page.getByRole('button', {name: /^Comments/}).click();
      if (commentNow !== undefined) await openThread();
    }

    test('shows the newer text after a restart, and Cancel keeps it', async ({page}) => {
      await startEdit('mine');
      await restart('newer');
      await expect(edit()).toHaveValue('mine');
      await expect(note()).toContainText('Your text replaces "newer"');
      await expect(note().getByRole('button', {name: 'Copy'})).toBeVisible();
      await page.getByRole('button', {name: 'Cancel', exact: true}).click();
      await expect(edit()).toBeHidden();
      await expect(page.getByText('newer', {exact: true})).toBeVisible();
      expect(await threads(first.entryId)).toEqual([['newer']]);
    });

    test('shows the newer text while the box is open, and Save replaces it', async () => {
      await startEdit('mine');
      await expect(edit()).toBeFocused();
      await expect(note()).toBeHidden();
      await change('newer');
      await expect(note()).toContainText('Your text replaces "newer"');
      await expect(edit()).toBeFocused();
      await edit().pressSequentially('!');
      await expect(edit()).toHaveValue('mine!');
      await expect(note()).toBeVisible();
      await save().click();
      await expect(edit()).toBeHidden();
      expect(await threads(first.entryId)).toEqual([['mine!']]);
    });

    test('is not saved before the newer text was shown', async () => {
      await startEdit('mine');
      await change('newer', false);
      await save().click();
      await expect(note()).toContainText('Your text replaces "newer"');
      await expect(edit()).toHaveValue('mine');
      expect(await threads(first.entryId)).toEqual([['newer']]);
      await save().click();
      await expect(edit()).toBeHidden();
      expect(await threads(first.entryId)).toEqual([['mine']]);
    });

    test('does not replace the newer text when nothing was typed', async ({page}) => {
      await startEdit('mine');
      await page.getByRole('button', {name: 'Cancel', exact: true}).click();
      await page.getByRole('button', {name: 'Edit', exact: true}).click();
      await change('newer', false);
      await save().click();
      await expect(edit()).toBeHidden();
      expect(await threads(first.entryId)).toEqual([['newer']]);
    });

    test('says nothing if both texts are the same, or the comment is unchanged', async () => {
      await startEdit('mine');
      await restart('old');
      await expect(edit()).toHaveValue('mine');
      await expect(note()).toBeHidden();
      await restart('mine');
      await expect(edit()).toHaveValue('mine');
      await expect(note()).toBeHidden();
    });

    test('says nothing about the own text that arrived without an answer', async ({page}) => {
      await startEdit('mine');
      await page.evaluate(() => {
        const api = window.__PLAYWRIGHT_UTILS__.demoApi;
        const editUserComment = api.editUserComment.bind(api);
        api.editUserComment = async (...args) => {
          api.editUserComment = editUserComment;
          await editUserComment(...args);
          return new Promise(() => {});
        };
      });
      await save().click();
      await expect.poll(() => threads(first.entryId)).toEqual([['mine']]);
      await connection(page, 'lost');
      await edit().fill('mine, longer');
      await connection(page, 'restored');
      await save().click();
      await expect(edit()).toBeHidden();
      expect(await threads(first.entryId)).toEqual([['mine, longer']]);
    });

    for (const [when, remove] of Object.entries({
      'while the box is open': () => change(undefined),
      'just before saving': async () => (await change(undefined, false), await save().click()),
      'before a restart': () => restart(),
    })) {
      test(`shows the typed text if the comment was deleted ${when}`, async ({page}) => {
        await startEdit('mine');
        await remove();
        const message = page.locator('[data-sonner-toast]').filter({hasText: '"old" was deleted while you were changing it'});
        await expect(message).toContainText('mine');
        await expect(message).toHaveCount(1);
        await expect(edit()).toBeHidden();
      });
    }
  });
});

test.describe('An entry edited in a dialog', () => {
  async function openDialog(page: Page) {
    // the review list after a task opens it
    await page.goto('/testing/project-view/tasks?taskId=sense-no-definition-en');
    await page.waitForFunction(() => window.__PLAYWRIGHT_UTILS__?.demoApi);
    const {id} = await new DemoProjectPage(page).api.createEntryWithHeadword('!!edited');
    await page.getByRole('row', {name: '!!edited'}).click();
    const dialog = page.getByRole('dialog');
    await dialog.locator('.ProseMirror').pressSequentially('done');
    await dialog.getByRole('button', {name: 'Close'}).last().click();
    await expect(dialog).toBeHidden();
    await page.getByRole('button', {name: 'Done', exact: true}).click();
    await page.getByRole('button', {name: /review/i}).first().click();
    await page.getByText('!!edited').click();
    const lexeme = dialog.locator('[data-field-id="lexemeForm"] input').first();
    await expect(lexeme).toHaveValue('!!edited');
    return {id, dialog, lexeme};
  }

  for (const [way, leave] of Object.entries(waysOut)) {
    test(`is saved by ${way}`, async ({page}) => {
      const {id, dialog, lexeme} = await openDialog(page);
      await lexeme.fill('!!changed');
      await leave(dialog);
      await expect(dialog).toBeHidden();
      await expect.poll(() => new DemoProjectPage(page).api.getEntryLexeme(id)).toBe('!!changed');
    });
  }

  test('Cancel after the page was hidden does not undo a newer change from elsewhere', async ({page}) => {
    const {id, dialog, lexeme} = await openDialog(page);
    const {api} = new DemoProjectPage(page);
    await lexeme.fill('!!changed');
    await page.evaluate(() => window.dispatchEvent(new Event('pagehide')));
    await expect.poll(() => api.getEntryLexeme(id)).toBe('!!changed');
    await page.waitForTimeout(300);
    await page.evaluate(async (id) => {
      const demoApi = window.__PLAYWRIGHT_UTILS__.demoApi;
      const entry = (await demoApi.getEntry(id))!;
      await demoApi.updateEntry(entry, {...entry, lexemeForm: {seh: '!!newer'}});
    }, id);
    await dialog.getByRole('button', {name: 'Cancel'}).click();
    await expect(dialog).toBeHidden();
    await page.waitForTimeout(1000);
    expect(await api.getEntryLexeme(id)).toBe('!!newer');
  });

  for (const isSaved of [true, false]) {
    test(`Cancel does not undo a change from elsewhere that arrives while ${isSaved ? 'it undoes the own one' : 'the own one is still being saved'}`, async ({page}) => {
      const {id, dialog, lexeme} = await openDialog(page);
      const {api} = new DemoProjectPage(page);
      await lexeme.fill('!!changed');
      const hidePage = () => page.evaluate(() => window.dispatchEvent(new Event('pagehide')));
      if (isSaved) {
        await hidePage();
        await expect.poll(() => api.getEntryLexeme(id)).toBe('!!changed');
        await page.waitForTimeout(300);
      }
      // Their change is stored before any save that is sent from here on
      await page.evaluate((id) => {
        const demoApi = window.__PLAYWRIGHT_UTILS__.demoApi;
        const updateEntry = demoApi.updateEntry.bind(demoApi);
        const updateIfUnchanged = demoApi.updateEntryIfUnchanged.bind(demoApi);
        let theirs: Promise<unknown> | undefined;
        const theirsFirst = () => theirs ??= (async () => {
          await new Promise(resolve => setTimeout(resolve, 1000));
          const entry = (await demoApi.getEntry(id))!;
          await updateEntry(entry, {...entry, lexemeForm: {seh: '!!newer'}});
        })();
        demoApi.updateEntry = async (before, after) => {
          await theirsFirst();
          return updateEntry(before, after);
        };
        demoApi.updateEntryIfUnchanged = async (before, after) => {
          await theirsFirst();
          return updateIfUnchanged(before, after);
        };
      }, id);
      if (!isSaved) await hidePage();
      await dialog.getByRole('button', {name: 'Cancel'}).click();
      await expect(dialog).toBeHidden();
      await expect.poll(() => api.getEntryLexeme(id)).toBe('!!newer');
      await page.waitForTimeout(500);
      expect(await api.getEntryLexeme(id)).toBe('!!newer');
    });
  }

  test('a meaning that just got a photo here can be deleted', async ({page}) => {
    const {id, dialog} = await openDialog(page);
    await dialog.locator('[data-field-id="pictures"] input[type="file"]').setInputFiles({name: 'photo.png', mimeType: 'image/png',
      buffer: Buffer.from('iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==', 'base64')});
    const addPicture = page.getByRole('dialog').filter({has: page.getByRole('heading', {name: 'Add picture'})});
    await addPicture.getByRole('button', {name: 'Add picture'}).click();
    const senses = () => page.evaluate(async (id) => (await window.__PLAYWRIGHT_UTILS__.demoApi.getEntry(id))!.senses.map(s => s.pictures.length), id);
    await expect.poll(senses).toEqual([1]);
    await dialog.getByRole('button', {name: 'Delete'}).first().click();
    await page.getByRole('alertdialog').getByRole('button', {name: /^Delete/}).click();
    await expect(dialog.locator('[data-field-id="pictures"]')).toHaveCount(0);
    await dialog.getByRole('button', {name: 'Save'}).click();
    await expect(dialog).toBeHidden();
    await expect.poll(senses).toEqual([]);
  });

  test('is not undone by Cancel while it loads the next time', async ({page}) => {
    const {id, dialog, lexeme} = await openDialog(page);
    const {api} = new DemoProjectPage(page);
    await lexeme.fill('!!changed');
    await dialog.getByRole('button', {name: 'Save'}).click();
    await expect.poll(() => api.getEntryLexeme(id)).toBe('!!changed');
    await expect(dialog).toBeHidden();
    await page.evaluate(() => {
      const demoApi = window.__PLAYWRIGHT_UTILS__.demoApi;
      const getEntry = demoApi.getEntry.bind(demoApi);
      demoApi.getEntry = () => {
        demoApi.getEntry = getEntry;
        return new Promise(() => {});
      };
    });
    await page.getByText('!!edited').click();
    await dialog.getByRole('button', {name: 'Cancel'}).click();
    await expect(dialog).toBeHidden();
    await page.waitForTimeout(300);
    expect(await api.getEntryLexeme(id)).toBe('!!changed');
  });

  test('is not saved by Cancel, also after the page was hidden', async ({page}) => {
    const {id, dialog, lexeme} = await openDialog(page);
    const {api} = new DemoProjectPage(page);
    await lexeme.fill('!!changed');
    await page.evaluate(() => window.dispatchEvent(new Event('pagehide')));
    await expect.poll(() => api.getEntryLexeme(id)).toBe('!!changed');
    await dialog.getByRole('button', {name: 'Cancel'}).click();
    await expect(dialog).toBeHidden();
    await expect.poll(() => api.getEntryLexeme(id)).toBe('!!edited');
  });
});
