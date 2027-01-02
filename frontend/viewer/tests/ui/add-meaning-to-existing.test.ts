import {expect, test, type Locator, type Page} from '@playwright/test';
import type {IEntry, ISense} from '$lib/dotnet-types';
import {DemoProjectPage} from './demo-project.page';

/** The new word dialog offers to add what was typed as a meaning of a word that exists already. */

const WORD = '0b6e4c5a-0000-4000-8000-000000000011';
const OTHER = '0b6e4c5a-0000-4000-8000-000000000012';

function word(id: string, form: string, glosses: string[]): IEntry {
  const senses = glosses.map((en, i): ISense => ({
    id: `${id}-${i}`, entryId: id, gloss: {en}, definition: {}, semanticDomains: [], exampleSentences: [], pictures: [],
  }));
  return {
    id, lexemeForm: {seh: form}, citationForm: {}, literalMeaning: {}, note: {}, morphType: 'Stem', homographNumber: 0, senses,
    components: [], complexForms: [], complexFormTypes: [], variantOf: [], variants: [], publishIn: [],
  } as unknown as IEntry;
}

async function start(page: Page) {
  await new DemoProjectPage(page).goto();
  await page.evaluate(async entries => {
    for (const entry of entries) await window.__PLAYWRIGHT_UTILS__.demoApi.createEntry(entry, {includeComplexFormsAndComponents: true, autoAddMainPublication: false});
  }, [word(WORD, 'kalumba', ['child', 'beginner', 'pupil', 'apprentice']), word(OTHER, 'zungulira', ['walk around'])]);
}

const getEntry = (page: Page, id = WORD) => page.evaluate(id => window.__PLAYWRIGHT_UTILS__.demoApi.getEntry(id), id);
const glosses = async (page: Page, id = WORD) => (await getEntry(page, id))!.senses.map(sense => sense.gloss.en);
const newWordDialog = (page: Page) => page.getByRole('dialog', {name: 'New word'});
const field = (within: Locator | Page, id: string) => within.locator(`[data-field-id="${id}"] input`).first();
const addButton = (page: Page) => newWordDialog(page).getByRole('button', {name: /^Add as new meaning of/});
const notice = (page: Page) => newWordDialog(page).getByTestId('add-meaning-notice');
const undoButton = (page: Page) => page.getByRole('button', {name: 'Undo'});
const strip = (page: Page) => newWordDialog(page).getByRole('button', {name: /already exist/}).first();

async function typeWord(page: Page, form: string, gloss?: string): Promise<Locator> {
  await page.getByRole('button', {name: /^new( word)?$/i}).first().click();
  const dialog = newWordDialog(page);
  // The dialog takes the focus a moment after it opens, and what is typed until then would go there
  await expect(field(dialog, 'lexemeForm')).toBeFocused();
  await field(dialog, 'lexemeForm').fill(form);
  if (gloss) await field(dialog, 'gloss').fill(gloss);
  await strip(page).click();
  return dialog;
}

/** Within the app: a reload would start a new demo project */
async function openWord(page: Page, id: string, form: string) {
  await page.evaluate(id => {
    history.pushState({}, '', `/testing/project-view/browse?entryId=${id}&entryOpen=true`);
    window.dispatchEvent(new PopStateEvent('popstate'));
  }, id);
  await expect(page.locator('header h2')).toContainText(form);
}

async function expectAtNewMeaning(page: Page, gloss: string) {
  await expect(newWordDialog(page)).toBeHidden();
  await expect(page.locator('header h2')).toContainText('kalumba');
  const added = page.locator('.highlight');
  await expect(field(added, 'gloss')).toHaveValue(gloss);
  await expect(field(added, 'gloss')).toBeInViewport();
}

test('adds what was typed as the last meaning, and shows it', async ({page}) => {
  await start(page);
  await typeWord(page, 'kalumba', 'student');
  await expect(notice(page)).toBeHidden();
  await addButton(page).dblclick();

  await expectAtNewMeaning(page, 'student');
  // Not in the gloss, where somebody still typing for the dialog would change it
  await expect(page.locator('.highlight').getByRole('group', {name: 'Gloss'})).toBeFocused();
  await page.keyboard.press('Tab');
  await expect(field(page.locator('.highlight'), 'gloss')).toBeFocused();
  expect(await glosses(page)).toEqual(['child', 'beginner', 'pupil', 'apprentice', 'student']);
});

for (const isClosed of [false, true]) {
  test(`adds what was typed while the meaning was being added${isClosed ? ' before closing' : ''}`, async ({page}) => {
    await start(page);
    await page.evaluate(() => {
      const api = window.__PLAYWRIGHT_UTILS__.demoApi;
      const createSense = api.createSense.bind(api);
      api.createSense = async (...args) => {
        await new Promise<void>(resolve => (window as unknown as {answer?: () => void}).answer = resolve);
        return createSense(...args);
      };
    });
    const dialog = await typeWord(page, 'kalumba', 'student');
    await addButton(page).click();
    await page.waitForFunction(() => 'answer' in window);
    await field(dialog, 'gloss').click();
    await page.keyboard.press('End');
    await page.keyboard.type(' of a school');
    if (isClosed) {
      await page.keyboard.press('Escape');
      await expect(dialog).toBeHidden();
    }
    await page.evaluate(() => (window as unknown as {answer: () => void}).answer());

    await expect(dialog).toBeHidden();
    await expect.poll(() => glosses(page)).toEqual(['child', 'beginner', 'pupil', 'apprentice', 'student of a school']);
    if (!isClosed) await expectAtNewMeaning(page, 'student of a school');

    await undoButton(page).click();
    await expect.poll(() => glosses(page)).toHaveLength(4);
  });
}

test('what is typed while the dialog closes is not added to anything', async ({page}) => {
  await start(page);
  const dialog = await typeWord(page, 'kalumba', 'student');
  await page.evaluate(() => {
    const api = window.__PLAYWRIGHT_UTILS__.demoApi;
    const createSense = api.createSense.bind(api);
    api.createSense = async (...args) => {
      await new Promise(resolve => {
        window.addEventListener('test-answer', resolve, {once: true});
        document.documentElement.dataset.asked = '';
      });
      return createSense(...args);
    };
  });
  await addButton(page).click();
  await dialog.locator('[data-field-id="definition"] .ProseMirror').first().click();
  await page.keyboard.type('some ');
  await expect(page.locator('html[data-asked]')).toBeAttached(); // an earlier answer would be missed
  await page.evaluate(() => window.dispatchEvent(new Event('test-answer')));
  // not .highlight, which is gone after 3 s
  const isShown = () => page.locator('[data-field-id="gloss"] input').evaluateAll((inputs: HTMLInputElement[]) => inputs.some(({value}) => value === 'student'));
  while (await dialog.isVisible() || !await isShown()) await page.keyboard.type('letters ');
  await page.keyboard.type('and more of them', {delay: 30});
  await page.evaluate(() => (document.activeElement as HTMLElement).blur()); // saves what was typed
  const all = ['child', 'beginner', 'pupil', 'apprentice', 'student'];
  expect(await page.locator('[data-field-id="gloss"] input').evaluateAll((inputs: HTMLInputElement[]) => inputs.map(({value}) => value).filter(Boolean))).toEqual(all);
  expect(await glosses(page)).toEqual(all);
  await expect(page.locator('[data-field-id="lexemeForm"] input').first()).toHaveValue('kalumba');
});

test('two clicks before the button is disabled add one meaning', async ({page}) => {
  await start(page);
  await typeWord(page, 'kalumba', 'student');
  await addButton(page).evaluate((button: HTMLElement) => { button.click(); button.click(); });
  await expectAtNewMeaning(page, 'student');
  await expect(undoButton(page)).toHaveCount(1);
  expect(await glosses(page)).toHaveLength(5);
});

test('undoes only what was added', async ({page}) => {
  await start(page);
  const before = await getEntry(page);
  await typeWord(page, 'kalumba', 'student');
  await addButton(page).click();
  await expect(page.getByText('Added "student" as a new meaning of kalumba')).toBeVisible();
  await undoButton(page).click();
  await expect.poll(() => getEntry(page)).toEqual(before);
  await expect(undoButton(page)).toBeHidden();
  await expect(page.locator('header h2')).toContainText('kalumba');
});

test('says what is left out, and that the gloss is there already', async ({page}) => {
  await start(page);
  const dialog = await typeWord(page, 'kalumb', 'child');
  await field(dialog, 'citationForm').fill('akalumba');
  await expect(notice(page)).toContainText('This word already has a meaning with the gloss "child".');
  await expect(notice(page).getByRole('listitem')).toHaveText([/^Word.*: kalumb$/, /^Display as.*: akalumba$/]);
  await expect(addButton(page)).toHaveAccessibleDescription(/left out.*akalumba/);
  await addButton(page).click();
  await expectAtNewMeaning(page, 'child');
  expect((await getEntry(page))!.citationForm).toEqual({});
});

test('works with the keyboard, and asks for a gloss first', async ({page}) => {
  await start(page);
  const dialog = await typeWord(page, 'kalumba');
  await expect(notice(page)).toContainText('fill in a gloss or definition first');
  await dialog.locator('li > button[aria-expanded="true"]').focus();
  await page.keyboard.press('Tab');
  await expect(addButton(page)).toBeFocused();
  await page.keyboard.press('Enter');
  await expect(field(dialog, 'gloss')).toBeFocused();
  expect(await glosses(page)).toHaveLength(4);

  await page.keyboard.type('student');
  await addButton(page).focus();
  await page.keyboard.press('Enter');
  await expectAtNewMeaning(page, 'student');
  const count = await page.evaluate(async () => (await window.__PLAYWRIGHT_UTILS__.demoApi.searchEntries('kalumba')).length);
  expect(count, 'no second word').toBe(1);
});

test('asks for a gloss when the part for the meaning was removed', async ({page}) => {
  await start(page);
  const dialog = await typeWord(page, 'kalumba');
  await dialog.locator('button').filter({has: page.locator('.i-mdi-trash-can')}).click();
  await expect(field(dialog, 'gloss')).toBeHidden();
  await addButton(page).click();
  await expect(field(dialog, 'gloss')).toBeFocused();
  expect(await glosses(page)).toHaveLength(4);
});

test('a word that only means the same is not offered', async ({page}) => {
  await start(page);
  await typeWord(page, 'qqqq', 'walk around');
  await expect(newWordDialog(page).getByRole('button', {name: 'Go to word'})).toBeVisible();
  await expect(addButton(page)).toBeHidden();
});

for (const merged of [false, true]) {
  test(`keeps what was typed when the word was just ${merged ? 'merged' : 'deleted'}`, async ({page}) => {
    await start(page);
    const dialog = await typeWord(page, 'kalumba', 'student');
    await expect(addButton(page)).toBeVisible();
    // The click comes before the news of the change
    await addButton(page).evaluate(async (button: HTMLElement, {merged, id, into}) => {
      const api = window.__PLAYWRIGHT_UTILS__.demoApi;
      const [source, target] = merged ? [await api.getEntry(id), await api.getEntry(into)] : [];
      if (source && target) void api.mergeEntries(source, target, {...target, senses: [...target.senses, ...source.senses]}, {});
      else void api.deleteEntry(id);
      button.click();
    }, {merged, id: WORD, into: OTHER});

    await expect(dialog.getByRole('alert')).toContainText(merged ? 'was just merged into zungulira' : 'was just deleted');
    await expect(field(dialog, 'lexemeForm')).toHaveValue('kalumba');
    await expect(field(dialog, 'gloss')).toHaveValue('student');
    await expect(addButton(page)).toBeHidden();
    await dialog.getByRole('button', {name: 'Add word'}).click();
    await expect(dialog).toBeHidden();
    await expect(field(page, 'gloss')).toHaveValue('student');
  });
}

test('closing the dialog while it saves keeps the meaning, and a new dialog open', async ({page}) => {
  await start(page);
  await page.evaluate(() => {
    const api = window.__PLAYWRIGHT_UTILS__.demoApi;
    const createSense = api.createSense.bind(api);
    api.createSense = async (...args) => {
      await new Promise(resolve => setTimeout(resolve, 1500));
      return createSense(...args);
    };
  });
  await typeWord(page, 'kalumba', 'student');
  await addButton(page).click();
  await expect(addButton(page)).toBeDisabled();
  await page.keyboard.press('Escape');
  await expect(newWordDialog(page)).toBeHidden();
  await page.getByRole('button', {name: /^new word$/i}).first().click();
  await field(newWordDialog(page), 'lexemeForm').fill('another');
  await expect(undoButton(page)).toBeVisible();
  expect(await glosses(page)).toContain('student');
  await expect(field(newWordDialog(page), 'lexemeForm')).toHaveValue('another');
});

test('says so when the word was gone after the dialog closed', async ({page}) => {
  await start(page);
  await typeWord(page, 'kalumba', 'student');
  await page.evaluate(id => {
    const api = window.__PLAYWRIGHT_UTILS__.demoApi;
    const getEntry = api.getEntry.bind(api);
    api.getEntry = async (...args) => {
      if (args[0] !== id) return getEntry(...args);
      await new Promise(resolve => setTimeout(resolve, 1500));
      return undefined;
    };
  }, WORD);
  await addButton(page).click();
  await page.keyboard.press('Escape');
  await expect(newWordDialog(page)).toBeHidden();
  await expect(page.getByText('Nothing was added, because that word was just deleted.')).toBeVisible();
  await expect(page.getByText('kalumba: student'), 'what was typed').toBeVisible();
});

test('a second try after an error does not add the meaning twice', async ({page}) => {
  await start(page);
  const dialog = await typeWord(page, 'kalumba', 'student');
  await page.evaluate(() => {
    const api = window.__PLAYWRIGHT_UTILS__.demoApi;
    const {createSense, getEntry} = api;
    api.createSense = async (...args) => {
      api.createSense = createSense;
      const sense = await createSense.apply(api, args);
      api.getEntry = () => { api.getEntry = getEntry; return Promise.reject(new Error('no answer')); };
      return sense;
    };
  });
  await addButton(page).click();
  await expect(page.getByText('no answer').first()).toBeVisible();
  await expect(addButton(page)).toBeEnabled();
  await field(dialog, 'gloss').fill('scholar');
  await addButton(page).click();
  await expectAtNewMeaning(page, 'scholar');
  expect((await glosses(page)).slice(4)).toEqual(['scholar']);
});

test('what is typed during a second try does not undo what somebody else wrote since the first', async ({page}) => {
  await start(page);
  const dialog = await typeWord(page, 'kalumba', 'student');
  await page.evaluate(id => {
    const api = window.__PLAYWRIGHT_UTILS__.demoApi;
    const {createSense, getEntry, updateEntry} = api;
    api.createSense = async (...args) => {
      api.createSense = createSense;
      await createSense.apply(api, args);
      const entry = (await getEntry.call(api, id))!;
      const senses = entry.senses.map((sense, i) => i < 4 ? sense : {...sense, definition: {en: {spans: [{text: 'elsewhere', ws: 'en'}]}}});
      await updateEntry.call(api, entry, {...entry, senses});
      // The dialog looks for the meaning after an error
      api.getEntry = () => Promise.reject(new Error('no answer'));
      throw new Error('no answer');
    };
    window.addEventListener('test-second-try', () => {
      api.getEntry = async (...args) => {
        await new Promise<void>(resolve => (window as unknown as {answer?: () => void}).answer = resolve);
        api.getEntry = getEntry;
        return getEntry.apply(api, args);
      };
    });
    // Like the backend, write only what differs
    api.updateEntry = async (before, after) => {
      const current = (await getEntry.call(api, id))!;
      const changed = Object.entries(after.senses[4]).filter(([key, value]) => JSON.stringify(value) !== JSON.stringify(before.senses[4][key as keyof ISense]));
      return updateEntry.call(api, current, {...current, senses: current.senses.with(4, {...current.senses[4], ...Object.fromEntries(changed)})});
    };
  }, WORD);
  await addButton(page).click();
  await expect(page.getByText('no answer').first()).toBeVisible();
  await expect(addButton(page)).toBeEnabled();
  await page.evaluate(() => window.dispatchEvent(new Event('test-second-try')));
  await addButton(page).click();
  await page.waitForFunction(() => 'answer' in window);
  await field(dialog, 'gloss').fill('scholar');
  await page.evaluate(() => (window as unknown as {answer: () => void}).answer());
  await expect(dialog).toBeHidden();
  await expect.poll(async () => (await getEntry(page))!.senses.slice(4).map(({gloss, definition}) => [gloss.en, definition.en?.spans[0].text]))
    .toEqual([['scholar', 'elsewhere']]);
});

test('a gloss that is emptied while the meaning is being added stays', async ({page}) => {
  await start(page);
  await page.evaluate(() => {
    const api = window.__PLAYWRIGHT_UTILS__.demoApi;
    const createSense = api.createSense.bind(api);
    api.createSense = async (...args) => {
      await new Promise<void>(resolve => (window as unknown as {answer?: () => void}).answer = resolve);
      return createSense(...args);
    };
  });
  const dialog = await typeWord(page, 'kalumba', 'student');
  await addButton(page).click();
  await page.waitForFunction(() => 'answer' in window);
  await field(dialog, 'gloss').fill('');
  await page.evaluate(() => (window as unknown as {answer: () => void}).answer());
  await expectAtNewMeaning(page, 'student');
});

test('the word that the user opened in the list stays open when another one changes', async ({page}) => {
  await start(page);
  await page.evaluate(entry => window.__PLAYWRIGHT_UTILS__.demoApi.createEntry(entry, {includeComplexFormsAndComponents: true, autoAddMainPublication: false}),
    word('0b6e4c5a-0000-4000-8000-000000000014', 'kalumbo', ['calabash']));
  const dialog = await typeWord(page, 'kalumb', 'student');
  const rows = dialog.locator('li > button');
  const first = rows.first(), second = rows.nth(1);
  await expect(first).toHaveAttribute('aria-expanded', 'true');
  await second.click();
  await expect(second).toHaveAttribute('aria-expanded', 'true');
  const id = (await first.innerText()).includes('kalumba') ? WORD : '0b6e4c5a-0000-4000-8000-000000000014';
  await page.evaluate(async id => {
    const api = window.__PLAYWRIGHT_UTILS__.demoApi;
    const sense = (await api.getEntry(id))!.senses[0];
    await api.updateSense(id, sense, {...sense, gloss: {en: 'changed elsewhere'}});
  }, id);
  await expect(first).toContainText('changed elsewhere');
  await expect(second).toHaveAttribute('aria-expanded', 'true');
});

test('says where the first try added the meaning when another word is picked for the second', async ({page}) => {
  await start(page);
  await page.evaluate(entry => window.__PLAYWRIGHT_UTILS__.demoApi.createEntry(entry, {includeComplexFormsAndComponents: true, autoAddMainPublication: false}),
    word('0b6e4c5a-0000-4000-8000-000000000013', 'kalumbo', ['calabash']));
  const dialog = await typeWord(page, 'kalumb', 'student');
  await page.evaluate(() => {
    const api = window.__PLAYWRIGHT_UTILS__.demoApi;
    const {createSense, getEntry} = api;
    api.createSense = async (...args) => {
      api.createSense = createSense;
      const sense = await createSense.apply(api, args);
      api.getEntry = () => { api.getEntry = getEntry; return Promise.reject(new Error('no answer')); };
      return sense;
    };
  });
  const pick = async (form: string) => {
    const button = dialog.getByRole('button', {name: `Add as new meaning of ${form}`});
    if (!await button.isVisible()) await dialog.locator('li > button').filter({hasText: form}).click();
    await button.click();
  };
  await pick('kalumba');
  await expect(page.getByText('no answer').first()).toBeVisible();
  await pick('kalumbo');
  await expect(dialog.getByRole('alert')).toContainText('Nothing was added to kalumbo, because the first try did add the meaning to kalumba.');
  await undoButton(page).click();
  await expect.poll(() => glosses(page)).toHaveLength(4);
  await pick('kalumbo');
  await expect(dialog).toBeHidden();
  expect(await glosses(page, '0b6e4c5a-0000-4000-8000-000000000013')).toEqual(['calabash', 'student']);
});

test('on a phone, opens the word again that was open before', async ({page}) => {
  await page.setViewportSize({width: 390, height: 844});
  await start(page);
  await openWord(page, WORD, 'kalumba');
  await page.locator('header button').first().click();
  await expect(page.locator('header h2')).toBeHidden();
  await typeWord(page, 'kalumba', 'student');
  await addButton(page).click();
  await expectAtNewMeaning(page, 'student');
});

async function openComponentPicker(page: Page, id: string, form: string): Promise<Locator> {
  await page.locator('button:has(.i-mdi-layers)').first().click();
  await page.getByRole('radio', {name: /FieldWorks Classic/}).click();
  await page.keyboard.press('Escape');
  await openWord(page, id, form);
  await page.getByRole('button', {name: 'Link a component', exact: true}).click();
  return page.getByRole('dialog', {name: 'Link a component'});
}

async function addSenseFromPicker(page: Page, picker: Locator) {
  await picker.getByRole('button', {name: 'New entry'}).click();
  const dialog = page.getByRole('dialog', {name: 'New entry'});
  await field(dialog, 'lexemeForm').fill('kalumba');
  await field(dialog, 'gloss').fill('student');
  await dialog.getByRole('button', {name: /already exist/}).first().click();
  await dialog.getByRole('button', {name: 'Add as new sense of kalumba'}).click();
  await expect(dialog).toBeHidden();
}

test('in the picker for a component, selects the entry', async ({page}) => {
  await start(page);
  const picker = await openComponentPicker(page, OTHER, 'zungulira');
  await picker.getByPlaceholder('Find entry...').fill('kalumba');
  await expect(picker.getByText('kalumba')).toBeVisible();
  await addSenseFromPicker(page, picker);
  await picker.getByRole('button', {name: /^Entry or sense:/}).click();
  await expect(picker.getByRole('row', {name: /student/})).toBeVisible();
  await expect(picker.getByRole('button', {name: 'Select entry'})).toBeEnabled();
});

test('the picker for a component drops a sense that is removed, e.g. by an undo', async ({page}) => {
  await start(page);
  const picker = await openComponentPicker(page, OTHER, 'zungulira');
  await picker.getByPlaceholder('Find entry...').fill('kalumba');
  await picker.getByText('kalumba').click();
  const last = picker.getByRole('row', {name: /apprentice/});
  await last.click();
  await expect(picker.getByRole('button', {name: 'Select sense'})).toBeEnabled();
  await page.evaluate(id => window.__PLAYWRIGHT_UTILS__.demoApi.deleteSense(id, `${id}-3`), WORD);
  // Not the whole entry instead
  await picker.getByRole('button', {name: 'Select sense'}).click();
  await expect(picker.getByRole('alert')).toContainText('apprentice), because it was deleted.');
  expect((await getEntry(page, OTHER))!.components).toEqual([]);
  await picker.getByText('Entry only').click();
  await expect(picker.getByRole('button', {name: 'Select entry'})).toBeEnabled();
});

test('in the picker for a component, the entry cannot be linked to itself', async ({page}) => {
  await start(page);
  const picker = await openComponentPicker(page, WORD, 'kalumba');
  await addSenseFromPicker(page, picker);
  await expect(picker.getByText('Current entry')).toBeVisible();
  await expect(picker.getByRole('button', {name: /^Entry or sense:/})).toBeHidden();
  await expect(picker.getByRole('button', {name: /^Select/})).toBeDisabled();
});

test('is not offered to somebody who may no longer edit', async ({page}) => {
  await start(page);
  await typeWord(page, 'kalumba', 'student');
  await expect(addButton(page)).toBeVisible();
  await page.evaluate(() => window.__PLAYWRIGHT_UTILS__.setWrite(false));
  await expect(addButton(page)).toBeHidden();
});
