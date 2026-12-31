import {expect, test, type Locator, type Page} from '@playwright/test';
import {ViewBase} from '$lib/dotnet-types/generated-types/MiniLcm/Models/ViewBase';
import type {IEntry} from '$lib/dotnet-types';
import {DemoProjectPage} from './demo-project.page';

/** What was typed for a new word is kept until its meaning is really in the existing word, and isn't added twice. */

const WORD = '0b6e4c5a-0000-4000-8000-000000000021';

const dialog = (page: Page) => page.getByRole('dialog', {name: 'New word'});
const field = (within: Locator | Page, id: string) => within.locator(`[data-field-id="${id}"] :is(input, [contenteditable="true"])`).first();
const addButton = (page: Page) => dialog(page).getByRole('button', {name: /^Add as new meaning of/});
const undoButton = (page: Page) => page.getByRole('button', {name: 'Undo', exact: true});
const glosses = (page: Page) => page.evaluate(async id => (await window.__PLAYWRIGHT_UTILS__.demoApi.getEntry(id))!.senses.map(sense => sense.gloss.en), WORD);
const connection = (page: Page, state: 'lost' | 'restored') => page.evaluate(state => window.dispatchEvent(new Event(`fwlite-connection-${state}`)), state);

test.beforeEach(async ({page}) => {
  await new DemoProjectPage(page).goto();
  await page.evaluate(async id => {
    const entry = {
      id, lexemeForm: {seh: 'kalumba'}, citationForm: {}, literalMeaning: {}, note: {}, morphType: 'Stem', homographNumber: 0,
      senses: [{id: `${id}-0`, entryId: id, gloss: {en: 'child'}, definition: {}, semanticDomains: [], exampleSentences: [], pictures: []}],
      components: [], complexForms: [], complexFormTypes: [], variantOf: [], variants: [], publishIn: [],
    } as unknown as IEntry;
    await window.__PLAYWRIGHT_UTILS__.demoApi.createEntry(entry, {includeComplexFormsAndComponents: true, autoAddMainPublication: false});
  }, WORD);
});

async function openDialog(page: Page) {
  await page.getByRole('button', {name: /^new( word)?$/i}).first().click();
  // The dialog takes the focus a moment after it opens, and what is typed until then would go there
  await expect(field(dialog(page), 'lexemeForm')).toBeFocused();
}

async function showDuplicates(page: Page) {
  await dialog(page).getByRole('button', {name: /already exist/}).first().click();
}

async function typeWord(page: Page, gloss?: string) {
  await openDialog(page);
  await field(dialog(page), 'lexemeForm').fill('kalumba');
  if (gloss) await field(dialog(page), 'gloss').fill(gloss);
  await showDuplicates(page);
}

/** The next call works, but its answer never comes */
function loseNextAnswer(page: Page, method: 'createSense' | 'createEntry') {
  return page.evaluate(method => {
    const api = window.__PLAYWRIGHT_UTILS__.demoApi as unknown as Record<string, (...args: unknown[]) => Promise<unknown>>;
    const original = api[method].bind(api);
    api[method] = async (...args) => {
      api[method] = original;
      await original(...args);
      return new Promise(() => {});
    };
  }, method);
}

/** @returns what lets the answer come: a fixed time can be over before a slow browser has done what the test does meanwhile */
async function holdCreateSense(page: Page): Promise<() => Promise<void>> {
  await page.evaluate(() => {
    const api = window.__PLAYWRIGHT_UTILS__.demoApi;
    const createSense = api.createSense.bind(api);
    api.createSense = async (...args) => {
      await new Promise(resolve => window.addEventListener('test-answer', resolve, {once: true}));
      document.documentElement.dataset.answered = 'true';
      return createSense(...args);
    };
  });
  return async () => {
    await expect(async () => {
      expect(await page.evaluate(() => {
        window.dispatchEvent(new Event('test-answer'));
        return new Promise(resolve => setTimeout(() => resolve(document.documentElement.dataset.answered)));
      })).toBe('true');
    }).toPass();
  };
}

test('the draft is gone once the meaning is added', async ({page}) => {
  await typeWord(page, 'student');
  await addButton(page).click();
  await expect(dialog(page)).toBeHidden();
  await openDialog(page);
  await expect(field(dialog(page), 'lexemeForm')).toHaveValue('');
  await expect(dialog(page).getByRole('status').filter({hasText: /unfinished/i})).toBeHidden();
});

test('closed while it saves, the draft is not offered meanwhile, and gone afterwards', async ({page}) => {
  const answer = await holdCreateSense(page);
  await typeWord(page, 'student');
  await addButton(page).click();
  await page.keyboard.press('Escape');
  await openDialog(page);
  await expect(field(dialog(page), 'lexemeForm')).toHaveValue('');
  await answer();
  await expect(undoButton(page)).toBeVisible();
  await page.keyboard.press('Escape');
  await openDialog(page);
  await expect(field(dialog(page), 'lexemeForm')).toHaveValue('');
  expect(await glosses(page)).toEqual(['child', 'student']);
});

test('closed while it saves, the draft stays when that fails', async ({page}) => {
  await page.evaluate(() => {
    window.__PLAYWRIGHT_UTILS__.demoApi.createSense = async () => {
      await new Promise(resolve => setTimeout(resolve, 1000));
      throw new Error('disk full');
    };
  });
  await typeWord(page, 'student');
  await addButton(page).click();
  await page.keyboard.press('Escape');
  await expect(page.getByText('disk full').first()).toBeVisible();
  await openDialog(page);
  await expect(field(dialog(page), 'lexemeForm')).toHaveValue('kalumba');
  await expect(field(dialog(page), 'gloss')).toHaveValue('student');
});

for (const reopen of [false, true]) {
  test(`a meaning whose answer got lost is not added twice${reopen ? ', also after closing the dialog' : ''}`, async ({page}) => {
    await loseNextAnswer(page, 'createSense');
    await typeWord(page, 'student');
    await addButton(page).click();
    await expect.poll(() => glosses(page)).toEqual(['child', 'student']);
    await connection(page, 'lost');
    await expect(dialog(page).getByRole('alert')).toContainText('The meaning may not have been added');
    await connection(page, 'restored');
    if (reopen) {
      await page.keyboard.press('Escape');
      await expect(dialog(page)).toBeHidden();
      await openDialog(page);
    }
    await field(dialog(page), 'gloss').fill('scholar');
    if (reopen) await showDuplicates(page);
    await addButton(page).click();
    await expect(dialog(page)).toBeHidden();
    await expect(undoButton(page)).toBeVisible();
    expect(await glosses(page)).toEqual(['child', 'scholar']);
    await openDialog(page);
    await expect(field(dialog(page), 'lexemeForm')).toHaveValue('');
  });
}

test('stays with its draft when the first try had added the meaning to another word', async ({page}) => {
  await page.evaluate(async id => {
    const api = window.__PLAYWRIGHT_UTILS__.demoApi;
    const entry = (await api.getEntry(id))!;
    await api.createEntry({...entry, id: crypto.randomUUID(), lexemeForm: {seh: 'kalumbas'}, senses: []}, {includeComplexFormsAndComponents: true, autoAddMainPublication: false});
  }, WORD);
  await loseNextAnswer(page, 'createSense');
  await typeWord(page, 'student');
  await addButton(page).first().click();
  await expect.poll(() => glosses(page)).toEqual(['child', 'student']);
  await connection(page, 'lost');
  await expect(dialog(page).getByRole('alert')).toBeVisible();
  await connection(page, 'restored');
  await dialog(page).locator('li > button').filter({hasText: 'kalumbas'}).click();
  await dialog(page).getByRole('button', {name: 'Add as new meaning of kalumbas'}).click();
  await expect(dialog(page).getByRole('alert')).toContainText('the first try did add the meaning to kalumba.');
  await page.keyboard.press('Escape');
  await openDialog(page);
  await expect(field(dialog(page), 'gloss')).toHaveValue('student');
  await showDuplicates(page);
  await dialog(page).locator('li > button').filter({hasText: 'kalumbas'}).click();
  await dialog(page).getByRole('button', {name: 'Add as new meaning of kalumbas'}).click();
  await expect(dialog(page)).toBeHidden();
  expect(await glosses(page)).toEqual(['child', 'student']);
  await expect(page.locator('header h2')).toContainText('kalumbas');
});

test('adds no meaning when the word itself was added after all', async ({page}) => {
  await loseNextAnswer(page, 'createEntry');
  await typeWord(page, 'student');
  await dialog(page).getByRole('button', {name: 'Add word'}).click();
  await expect.poll(() => page.evaluate(() => window.__PLAYWRIGHT_UTILS__.demoApi.countEntries('kalumba'))).toBe(2);
  await connection(page, 'lost');
  await expect(dialog(page).getByRole('alert')).toBeVisible();
  await connection(page, 'restored');
  await dialog(page).getByRole('button', {name: /^Add as new meaning of/}).first().click();
  await expect(dialog(page).getByRole('alert')).toContainText('already added the first time');
  await dialog(page).getByRole('button', {name: 'Add word'}).click();
  await expect(dialog(page)).toBeHidden();
  expect(await glosses(page)).toEqual(['child']);
  expect(await page.evaluate(() => window.__PLAYWRIGHT_UTILS__.demoApi.countEntries('kalumba'))).toBe(2);
});

async function useCustomView(page: Page, senseFields: string[]) {
  const toFields = (ids: string[]) => ids.map(fieldId => ({fieldId}));
  await page.evaluate(view => window.__PLAYWRIGHT_UTILS__.addCustomView(view), {
    id: crypto.randomUUID(), name: 'Test view', base: ViewBase.FwLite, entryFields: toFields(['lexemeForm']), senseFields: toFields(senseFields), exampleFields: [],
  });
  await page.locator('button:has(.i-mdi-layers)').first().click();
  await page.getByRole('radio', {name: 'Test view'}).click();
  await page.keyboard.press('Escape');
}

test('asks for the definition when the view hides the gloss', async ({page}) => {
  await useCustomView(page, ['definition']);
  await typeWord(page);
  await addButton(page).click();
  await expect(field(dialog(page), 'definition')).toBeFocused();
  expect(await glosses(page)).toHaveLength(1);
});

test('is not offered when the view shows neither gloss nor definition', async ({page}) => {
  await useCustomView(page, ['partOfSpeechId']);
  await typeWord(page);
  await expect(dialog(page).getByRole('button', {name: 'Go to word'}).first()).toBeVisible();
  await expect(addButton(page)).toBeHidden();
});

test('keeps what was typed in the existing word just before', async ({page}) => {
  await page.evaluate(id => {
    history.pushState({}, '', `/testing/project-view/browse?entryId=${id}&entryOpen=true`);
    window.dispatchEvent(new PopStateEvent('popstate'));
  }, WORD);
  await expect(page.locator('header h2')).toContainText('kalumba');
  await field(page, 'citationForm').fill('akalumba');
  await typeWord(page, 'student');
  await addButton(page).click();
  await expect(dialog(page)).toBeHidden();
  await expect.poll(() => glosses(page)).toEqual(['child', 'student']);
  await expect.poll(() => page.evaluate(async id => (await window.__PLAYWRIGHT_UTILS__.demoApi.getEntry(id))!.citationForm.seh, WORD)).toBe('akalumba');
  await expect(page.locator('.highlight')).toBeVisible();
  await expect(field(page, 'citationForm')).toHaveValue('akalumba');
});

for (const [change, later, added] of [
  ['typed', {gloss: 'student at a school', definition: 'who learns'}, ['student at a school', 'en: who learns']],
  ['typed before Escape', {gloss: 'student at a school', definition: 'who learns'}, ['student at a school', 'en: who learns']],
  ['typed before Cancel', {gloss: 'student at a school', definition: 'who learns'}, ['student', undefined]],
  ['emptied', {gloss: ''}, ['student', undefined]],
] as const) {
  test(`what was ${change} while it saves is ${added[1] ? 'saved too' : 'not taken over'}`, async ({page}) => {
    const answer = await holdCreateSense(page);
    await typeWord(page, 'student');
    await addButton(page).click();
    await expect(addButton(page)).toBeDisabled();
    for (const [id, text] of Object.entries(later)) await field(dialog(page), id).fill(text);
    if (change === 'typed before Escape') await page.keyboard.press('Escape');
    if (change === 'typed before Cancel') await dialog(page).getByRole('button', {name: 'Cancel'}).click();
    await answer();
    await expect(undoButton(page)).toBeVisible();
    await expect(dialog(page)).toBeHidden();
    const meanings = () => page.evaluate(async id => (await window.__PLAYWRIGHT_UTILS__.demoApi.getEntry(id))!.senses
      .map(sense => [sense.gloss.en, sense.definition.en?.spans.map(span => `${span.ws}: ${span.text}`).join()]), WORD);
    await page.waitForTimeout(300);
    await expect.poll(meanings).toEqual([['child', undefined], [...added]]);

    // Nobody else changed it, so Undo doesn't ask
    await undoButton(page).click();
    await expect.poll(meanings).toEqual([['child', undefined]]);
  });
}

test('what is typed while it saves takes nothing away that somebody else added to the meaning', async ({page}) => {
  await page.evaluate(() => {
    const api = window.__PLAYWRIGHT_UTILS__.demoApi;
    const createSense = api.createSense.bind(api);
    api.createSense = async (entryId, sense) => {
      await new Promise(resolve => setTimeout(resolve, 1500));
      const created = await createSense(entryId, sense);
      const before = (await api.getEntry(entryId))!;
      const after = structuredClone(before);
      after.senses[1].definition.en = {spans: [{text: 'theirs', ws: 'en'}]};
      await api.updateEntry(before, after);
      return created;
    };
  });
  await typeWord(page, 'student');
  await addButton(page).click();
  await expect(addButton(page)).toBeDisabled();
  await field(dialog(page), 'gloss').fill('student at a school');
  await expect(dialog(page)).toBeHidden();
  await expect.poll(() => glosses(page)).toEqual(['child', 'student at a school']);
  expect(await page.evaluate(async id => (await window.__PLAYWRIGHT_UTILS__.demoApi.getEntry(id))!.senses[1].definition.en?.spans[0].text, WORD)).toBe('theirs');
});
