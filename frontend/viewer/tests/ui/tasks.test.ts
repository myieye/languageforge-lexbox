import {expect, test, type Locator, type Page} from '@playwright/test';

const tasksUrl = '/testing/project-view/tasks';

test('tasks page: open, close, deep-link back, help card', async ({page}) => {
  await page.goto(tasksUrl);
  await expect(page.getByRole('heading', {name: 'All tasks'})).toBeVisible();

  let taskId = '';
  let otherTaskId = '';
  await test.step('picking a multi-language field shows its languages; starting a task opens it', async () => {
    // Rows that start a task directly carry data-task-id; the others have a language step.
    const field = page.locator('[data-field-key]:not([data-task-id])').first();
    await field.click();
    await expect(page).toHaveURL(/[?&]field=/);
    await expect(page.locator('#task-languages-heading')).toBeVisible();
    const languageRow = page.locator('[data-task-id]:not([data-field-key])').first();
    await expect(languageRow).toBeVisible();
    taskId = (await languageRow.getAttribute('data-task-id'))!;
    otherTaskId = (await page.locator('[data-task-id]:not([data-field-key])').nth(1).getAttribute('data-task-id'))!;
    await languageRow.click();
    await expect(page).toHaveURL(new RegExp(`[?&]taskId=${taskId}`));
    await expect(page.getByRole('button', {name: 'Back to tasks'}).first()).toBeVisible();
  });

  await test.step('Back button returns to the list, focuses the task row, and lists it under Recent', async () => {
    await page.getByRole('button', {name: 'Back to tasks'}).first().click();
    await expect(page).not.toHaveURL(/taskId=/);
    await expect(page.getByRole('heading', {name: 'All tasks'})).toBeVisible();
    await expect(page.locator(`[data-task-id="${taskId}"]`)).toBeFocused();
    await expect(page.getByRole('heading', {name: 'Recent'})).toBeVisible();
    await expect(page.locator(`[data-recent-task-id="${taskId}"]`)).toBeVisible();
  });

  await test.step('a deep-linked task counts as recent, and browser Back after closing it does not reopen it', async () => {
    await page.goto(`${tasksUrl}?taskId=${otherTaskId}`);
    await expect(page.getByRole('button', {name: 'Back to tasks'}).first()).toBeVisible();
    await page.getByRole('button', {name: 'Back to tasks'}).first().click();
    await expect(page.getByRole('heading', {name: 'All tasks'})).toBeVisible();
    await expect(page.locator(`[data-recent-task-id="${otherTaskId}"]`)).toBeVisible();
    await page.goBack();
    await expect(page).not.toHaveURL(/taskId=/);
    await expect(page.getByRole('button', {name: 'Back to tasks'})).toHaveCount(0);
  });

  await test.step('help card stays dismissed after reload', async () => {
    // Opening a task above already dismissed it; reopen it to test dismissing explicitly.
    await page.goto(tasksUrl);
    const help = page.getByRole('button', {name: 'How tasks work'});
    await help.click();
    await expect(page.locator('#tasks-help')).toBeVisible();
    await page.getByRole('button', {name: 'Got it'}).click();
    await expect(page.locator('#tasks-help')).toBeHidden();
    await page.reload();
    await expect(page.getByRole('heading', {name: 'All tasks'})).toBeVisible();
    await expect(page.locator('#tasks-help')).toBeHidden();
  });
});

test('tasks page: Back skips field picks on desktop but steps out of a field on phones', async ({page}) => {
  const multiLanguageField = page.locator('[data-field-key]:not([data-task-id])');

  await test.step('desktop: picking fields replaces history', async () => {
    await page.goto('/testing/project-view/browse');
    await page.goto(tasksUrl);
    await multiLanguageField.nth(0).click();
    await multiLanguageField.nth(1).click();
    await expect(page).toHaveURL(/[?&]field=/);
    await page.goBack();
    await expect(page).toHaveURL(/\/browse/);
  });

  await test.step('phone: Back leaves the picked field', async () => {
    await page.setViewportSize({width: 375, height: 812});
    await page.goto(tasksUrl);
    await multiLanguageField.first().click();
    await expect(page.locator('#task-languages-heading')).toBeVisible();
    await page.goBack();
    await expect(page).not.toHaveURL(/field=/);
    await expect(page.getByRole('heading', {name: 'All tasks'})).toBeVisible();
  });
});

type DoubleSaveWindow = {saves: number, holdIndexLookups?: Promise<void>, releaseIndexLookups?: () => void};

test('task drawer: Next again while moving to the next entry does not save the subject twice', async ({page}) => {
  await page.goto(`${tasksUrl}?taskId=missing-part-of-speech`);
  await page.waitForFunction(() => window.__PLAYWRIGHT_UTILS__?.demoApi);
  await page.evaluate(async () => {
    const api = window.__PLAYWRIGHT_UTILS__.demoApi;
    const w = window as unknown as DoubleSaveWindow;
    w.saves = 0;
    const updateEntry = api.updateEntry.bind(api);
    api.updateEntry = async (...args) => {
      w.saves++;
      return updateEntry(...args);
    };
    const getEntryIndex = api.getEntryIndex.bind(api);
    api.getEntryIndex = async (...args) => {
      await w.holdIndexLookups;
      return getEntryIndex(...args);
    };
    const id = crypto.randomUUID();
    await api.createEntry({
      id, lexemeForm: {seh: '!!doublesave'}, citationForm: {}, note: {}, literalMeaning: {},
      senses: [{id: crypto.randomUUID(), entryId: id, gloss: {en: 'gloss'}, definition: {}, semanticDomains: [], exampleSentences: [], pictures: []}],
      components: [], complexForms: [], complexFormTypes: [], variantOf: [], variants: [], publishIn: [],
    } as unknown as Parameters<typeof api.createEntry>[0], {includeComplexFormsAndComponents: true, autoAddMainPublication: false});
  });

  await page.getByRole('row', {name: /doublesave/}).click();
  const dialog = page.getByRole('dialog');
  const progress = dialog.getByRole('progressbar', {name: 'Progress'});
  await expect(progress).toHaveAttribute('aria-valuetext', '0 of 10 done');
  await dialog.getByRole('combobox').first().click();
  await page.getByRole('option', {checked: false}).first().click();
  await page.evaluate(() => {
    const w = window as unknown as DoubleSaveWindow;
    w.holdIndexLookups = new Promise(resolve => w.releaseIndexLookups = resolve);
  });
  // Saves already, so the list drops the entry and finding the next one asks the api.
  await page.evaluate(() => window.dispatchEvent(new Event('pagehide')));
  await expect(page.locator('[role=row]').filter({hasText: 'doublesave'})).toHaveCount(0);
  const next = dialog.getByRole('button', {name: 'Next'});
  await next.click();
  await expect(progress).toHaveAttribute('aria-valuetext', '1 of 10 done');
  await next.click();
  await expect(progress).toHaveAttribute('aria-valuetext', '1 of 10 done');
  await page.evaluate(() => (window as unknown as DoubleSaveWindow).releaseIndexLookups!());

  await expect(dialog.getByText('!!doublesave')).toBeHidden();
  expect(await page.evaluate(() => (window as unknown as DoubleSaveWindow).saves)).toBe(1);
});

test('task drawer: a ticked semantic domain is saved by Next and dropped by Skip, with the list still open', async ({page}) => {
  await page.goto(`${tasksUrl}?taskId=missing-semantic-domain`);
  await page.waitForFunction(() => window.__PLAYWRIGHT_UTILS__?.demoApi);
  const [nextEntryId, skipEntryId] = await page.evaluate(async () => {
    const api = window.__PLAYWRIGHT_UTILS__.demoApi;
    const ids: string[] = [];
    for (const headword of ['!!onedomain', '!!skipdomain']) {
      const id = crypto.randomUUID();
      await api.createEntry({
        id, lexemeForm: {seh: headword}, citationForm: {}, note: {}, literalMeaning: {},
        senses: [{id: crypto.randomUUID(), entryId: id, gloss: {en: 'gloss'}, definition: {}, semanticDomains: [], exampleSentences: [], pictures: []}],
        components: [], complexForms: [], complexFormTypes: [], variantOf: [], variants: [], publishIn: [],
      } as unknown as Parameters<typeof api.createEntry>[0], {includeComplexFormsAndComponents: true, autoAddMainPublication: false});
      ids.push(id);
    }
    return ids;
  });
  function savedDomains(entryId: string) {
    return page.evaluate(async (id) => {
      const entry = await window.__PLAYWRIGHT_UTILS__.demoApi.getEntry(id);
      return entry?.senses[0].semanticDomains.map((d) => d.name['en']);
    }, entryId);
  }

  await page.getByRole('row', {name: /onedomain/}).click();
  const dialog = page.getByRole('dialog');
  const next = dialog.getByRole('button', {name: 'Next'});
  const progress = dialog.getByRole('progressbar', {name: 'Progress'});
  async function tickFruit() {
    await expect(next).toBeDisabled();
    await dialog.locator('[data-field-id="semanticDomains"]').getByRole('combobox').click();
    await page.getByRole('option', {name: 'Fruit'}).click();
    await expect(page.getByRole('option', {name: 'Fruit'})).toHaveAttribute('aria-checked', 'true');
    await expect(next).toBeEnabled();
  }

  await test.step('Next saves the tick', async () => {
    await tickFruit();
    await next.click();
    await expect(progress).toHaveAttribute('aria-valuetext', /^1 of /);
    expect(await savedDomains(nextEntryId)).toEqual(['Fruit']);
  });

  await test.step('Skip drops the tick instead of passing it on to the next subject', async () => {
    await expect(dialog.getByText('!!skipdomain').first()).toBeVisible();
    await tickFruit();
    await dialog.getByRole('button', {name: 'Skip'}).click();
    await expect(dialog.getByText('!!skipdomain')).toBeHidden();
    await expect(next).toBeDisabled();
    await expect(progress).toHaveAttribute('aria-valuetext', /^1 of /);
    expect(await savedDomains(skipEntryId)).toEqual([]);
  });
});

test('task drawer on a phone: a semantic domain picked in the drawer list stays picked after Done', async ({page}) => {
  await page.setViewportSize({width: 375, height: 812});
  await page.goto(`${tasksUrl}?taskId=missing-semantic-domain`);
  await page.waitForFunction(() => window.__PLAYWRIGHT_UTILS__?.demoApi);
  const entryId = await page.evaluate(async () => {
    const api = window.__PLAYWRIGHT_UTILS__.demoApi;
    const id = crypto.randomUUID();
    await api.createEntry({
      id, lexemeForm: {seh: '!!phonedomain'}, citationForm: {}, note: {}, literalMeaning: {},
      senses: [{id: crypto.randomUUID(), entryId: id, gloss: {en: 'gloss'}, definition: {}, semanticDomains: [], exampleSentences: [], pictures: []}],
      components: [], complexForms: [], complexFormTypes: [], variantOf: [], variants: [], publishIn: [],
    } as unknown as Parameters<typeof api.createEntry>[0], {includeComplexFormsAndComponents: true, autoAddMainPublication: false});
    return id;
  });

  await page.getByRole('row', {name: /phonedomain/}).click();
  const field = page.locator('[data-field-id="semanticDomains"]');
  const next = page.getByRole('button', {name: 'Next'});
  await expect(next).toBeDisabled();
  await field.getByRole('combobox').click();
  await page.getByRole('option', {name: 'Fruit'}).click();
  await expect(page.getByRole('option', {name: 'Fruit'})).toHaveAttribute('aria-checked', 'true');
  await page.getByRole('button', {name: 'Done', exact: true}).last().click();
  await expect(page.getByRole('option', {name: 'Fruit'})).toBeHidden();

  await expect(field.getByRole('combobox')).toContainText('Fruit');
  await expect(next).toBeEnabled();
  await next.click();
  await expect(page.getByRole('progressbar', {name: 'Progress'})).toHaveAttribute('aria-valuetext', /^1 of /);
  expect(await page.evaluate(async (id) => {
    const entry = await window.__PLAYWRIGHT_UTILS__.demoApi.getEntry(id);
    return entry?.senses[0].semanticDomains.map((d) => d.name['en']);
  }, entryId)).toEqual(['Fruit']);
});

test('read-only projects send /tasks to Browse and hide Tasks in the sidebar', async ({page}) => {
  await page.goto(tasksUrl);
  await expect(page.getByRole('heading', {name: 'All tasks'})).toBeVisible();

  await page.evaluate(async () => {
    await window.__PLAYWRIGHT_UTILS__.setWrite(false);
  });
  await expect(page).toHaveURL(/\/browse/);
  await expect(page.getByRole('heading', {name: 'All tasks'})).toHaveCount(0);
  await expect(page.getByRole('button', {name: 'Tasks', exact: true})).toHaveCount(0);
});

test('task drawer: the edge around the field is not cut off above the buttons', async ({page}) => {
  await page.goto(`${tasksUrl}?taskId=missing-part-of-speech`);
  await page.getByRole('row').first().click();
  const field = page.getByRole('dialog').getByRole('combobox').first();
  await expect(field).toBeVisible();
  const room = await field.evaluate(el => el.closest('.overflow-y-auto')!.getBoundingClientRect().bottom - el.getBoundingClientRect().bottom);
  expect(room).toBeGreaterThanOrEqual(3);
});

test('task drawer: a tall entry on a short screen keeps Next on screen', async ({page}) => {
  await page.setViewportSize({width: 375, height: 420});
  await page.goto(`${tasksUrl}?taskId=sense-no-gloss-en`);
  await page.waitForFunction(() => window.__PLAYWRIGHT_UTILS__?.demoApi);
  await page.evaluate(async () => {
    const id = crypto.randomUUID();
    function sense() {
      return {
        id: crypto.randomUUID(), entryId: id, gloss: {}, semanticDomains: [], exampleSentences: [], pictures: [],
        definition: {en: {spans: [{text: 'a definition long enough to wrap over a couple of lines on a phone', ws: 'en'}]}},
      };
    }
    await window.__PLAYWRIGHT_UTILS__.demoApi.createEntry({
      id, lexemeForm: {seh: '!!tallentry'}, citationForm: {}, note: {}, literalMeaning: {},
      senses: [sense(), sense()],
      components: [], complexForms: [], complexFormTypes: [], variantOf: [], variants: [], publishIn: [],
    } as unknown as Parameters<typeof window.__PLAYWRIGHT_UTILS__.demoApi.createEntry>[0], {includeComplexFormsAndComponents: true, autoAddMainPublication: false});
  });

  await page.getByRole('row', {name: /tallentry/}).click();
  const dialog = page.getByRole('dialog');
  const gloss = dialog.getByRole('textbox', {name: 'Eng'});
  // fill() scrolls the field into view itself, so check it opened on screen first
  await expect(gloss).toBeFocused();
  // The total comes a moment later and must not push the field off the screen
  await expect(dialog.getByRole('progressbar', {name: 'Progress'})).toHaveAttribute('aria-valuetext', '0 of 4 done');
  await expect(gloss).toBeInViewport({ratio: 1});
  await gloss.fill('gloss');
  const next = dialog.getByRole('button', {name: 'Next'});
  await expect(next).toBeInViewport({ratio: 1});
  await next.click();
  await expect(dialog.getByRole('progressbar', {name: 'Progress'})).toHaveAttribute('aria-valuetext', '1 of 4 done');
});

/** Leaves these words, with this many meanings each, as the only ones that lack a part of speech. */
async function leaveWithoutPartOfSpeech(page: Page, words: Record<string, number>) {
  await page.waitForFunction(() => window.__PLAYWRIGHT_UTILS__?.demoApi);
  await page.evaluate(async (words) => {
    const api = window.__PLAYWRIGHT_UTILS__.demoApi;
    const [noun] = await api.getPartsOfSpeech();
    const entries = await api.getEntries({offset: 0, count: 5000, filter: {gridifyFilter: 'Senses.PartOfSpeechId='}} as Parameters<typeof api.getEntries>[0]);
    for (const entry of entries) {
      await api.updateEntry(entry, {...entry, senses: entry.senses.map(s => ({...s, partOfSpeechId: noun.id, partOfSpeech: noun}))});
    }
    for (const [headword, senseCount] of Object.entries(words)) {
      const id = crypto.randomUUID();
      function sense() {
        return {id: crypto.randomUUID(), entryId: id, gloss: {en: 'gloss'}, definition: {}, semanticDomains: [], exampleSentences: [], pictures: []};
      }
      await api.createEntry({
        id, lexemeForm: {seh: headword}, citationForm: {}, note: {}, literalMeaning: {},
        senses: Array.from({length: senseCount}, sense),
        components: [], complexForms: [], variantOf: [], variants: [], complexFormTypes: [], publishIn: [],
      } as unknown as Parameters<typeof api.createEntry>[0], {includeComplexFormsAndComponents: true, autoAddMainPublication: false});
    }
  }, words);
  await expect(page.getByRole('row')).toHaveCount(Object.keys(words).length);
}

async function pickPartOfSpeechAndGoOn(dialog: Locator) {
  await dialog.getByRole('combobox').first().click();
  await dialog.page().getByRole('option', {checked: false}).first().click();
  await dialog.getByRole('button', {name: 'Next'}).click();
}

test('task drawer: the total is what is left to fill in, not always 10', async ({page}) => {
  await page.goto(`${tasksUrl}?taskId=missing-part-of-speech`);
  await leaveWithoutPartOfSpeech(page, {'!!one': 1, '!!two': 2});
  const dialog = page.getByRole('dialog');
  const progress = dialog.getByRole('progressbar', {name: 'Progress'});

  await test.step('from the last word only that word counts', async () => {
    await page.getByRole('row', {name: /!!two/}).click();
    await expect(progress).toHaveAttribute('aria-valuetext', '0 of 2 done');
    await dialog.getByRole('button', {name: 'Close'}).last().click();
    await expect(dialog).toBeHidden();
  });

  await test.step('from the first word it counts every meaning, and saving does not change it', async () => {
    await page.getByRole('row', {name: /!!one/}).click();
    await expect(progress).toHaveAttribute('aria-valuetext', '0 of 3 done');
    await pickPartOfSpeechAndGoOn(dialog);
    await expect(dialog.getByText('!!two')).toBeVisible();
    await expect(progress).toHaveAttribute('aria-valuetext', '1 of 3 done');
  });

  await test.step('closing and going on keeps what was done', async () => {
    await dialog.getByRole('button', {name: 'Close'}).last().click();
    await expect(dialog).toBeHidden();
    await expect(page.getByRole('row')).toHaveCount(1);
    await page.getByRole('row', {name: /!!two/}).click();
    await expect(progress).toHaveAttribute('aria-valuetext', '1 of 3 done');
    await pickPartOfSpeechAndGoOn(dialog);
    await expect(progress).toHaveAttribute('aria-valuetext', '2 of 3 done');
    await pickPartOfSpeechAndGoOn(dialog);
    await expect(page.getByRole('heading', {name: 'This task is complete'})).toBeVisible();
  });
});

test('task drawer: Skip leaves the total as it was', async ({page}) => {
  await page.goto(`${tasksUrl}?taskId=missing-part-of-speech`);
  await leaveWithoutPartOfSpeech(page, {'!!one': 1, '!!two': 1, '!!zwei': 1});
  const dialog = page.getByRole('dialog');
  const progress = dialog.getByRole('progressbar', {name: 'Progress'});
  await page.getByRole('row', {name: /!!one/}).click();
  await expect(progress).toHaveAttribute('aria-valuetext', '0 of 3 done');
  // A recount would now never finish, and leave no total.
  await page.evaluate(() => {
    const api = window.__PLAYWRIGHT_UTILS__.demoApi;
    api.getEntries = () => new Promise(() => {});
  });
  await dialog.getByRole('button', {name: 'Skip'}).click();
  await expect(dialog.getByText('!!two')).toBeVisible();
  await expect(progress).toHaveAttribute('aria-valuetext', '0 of 3 done');
});

test('task drawer: a slow count for a closed word does not replace the total of the open one', async ({page}) => {
  await page.goto(`${tasksUrl}?taskId=missing-part-of-speech`);
  await leaveWithoutPartOfSpeech(page, {'!!one': 1, '!!two': 2});
  await page.evaluate(() => {
    const api = window.__PLAYWRIGHT_UTILS__.demoApi;
    const getEntryIndex = api.getEntryIndex.bind(api);
    let first = true;
    api.getEntryIndex = async (...args) => {
      if (first) {
        first = false;
        await new Promise((resolve) => window.addEventListener('first-count', resolve, {once: true}));
      }
      return getEntryIndex(...args);
    };
  });
  const dialog = page.getByRole('dialog');
  const progress = dialog.getByRole('progressbar', {name: 'Progress'});
  await page.getByRole('row', {name: /!!one/}).click();
  await dialog.getByRole('button', {name: 'Close'}).last().click();
  await expect(dialog).toBeHidden();
  await page.getByRole('row', {name: /!!two/}).click();
  await expect(progress).toHaveAttribute('aria-valuetext', '0 of 2 done');
  await page.evaluate(() => window.dispatchEvent(new Event('first-count')));
  // the first count, 3, needs a moment to arrive
  await page.waitForTimeout(1000);
  await expect(progress).toHaveAttribute('aria-valuetext', '0 of 2 done');
});

test('task drawer: says which language to fill in, by name', async ({page}) => {
  await page.goto(`${tasksUrl}?taskId=entry-no-headword-seh-fonipa-x-etic`);
  await expect(page.getByRole('heading', {level: 1, name: 'Word or Display as'})).toBeVisible();
  await page.getByRole('row').first().click();
  await expect(page.getByRole('dialog').getByText('Sena seh', {exact: true})).toBeVisible();
});

test('leaving a task on a phone while its list still scrolls to the picked word shows no error', async ({page}) => {
  const errors: string[] = [];
  page.on('pageerror', error => {
    // WebKit reports it here, and the app ignores it too (global-errors.ts)
    if (!error.message.includes('ResizeObserver loop')) errors.push(error.message);
  });
  await page.setViewportSize({width: 375, height: 700});
  await page.goto(tasksUrl);
  await page.locator('[data-task-id="missing-semantic-domain"]').first().click();
  const list = page.locator('[role="grid"]');
  await expect(list.locator('[role="row"]:not([data-skeleton])').first()).toBeVisible();

  const scrolled = await list.evaluate(async table => {
    const view = table.getBoundingClientRect();
    // cut off at the bottom, so the list centers it
    const row = [...table.querySelectorAll<HTMLElement>('[role="row"]:not([data-skeleton])')]
      .find(elem => elem.getBoundingClientRect().bottom > view.bottom)!;
    const before = row.getBoundingClientRect().top;
    row.click();
    for (let frame = 0; frame < 30 && row.isConnected && row.getBoundingClientRect().top === before; frame++) {
      await new Promise(requestAnimationFrame);
    }
    const moved = row.getBoundingClientRect().top !== before;
    history.go(-2);
    return moved;
  });
  expect(scrolled).toBe(true);
  await expect(page.getByRole('heading', {name: 'All tasks'})).toBeVisible();

  // longer than the list waits to see whether it moved
  await page.waitForTimeout(600);
  expect(errors).toEqual([]);
});
