import {expect, test, type Page} from '@playwright/test';
import type {IEntry} from '$lib/dotnet-types';
import {DemoProjectPage} from './demo-project.page';

function collectPageErrors(page: Page): string[] {
  const pageErrors: string[] = [];
  page.on('pageerror', (error) => {
    // harmless, and the app's global error handler ignores it too
    if (!error.message.includes('ResizeObserver loop')) pageErrors.push(error.message);
  });
  return pageErrors;
}

/** Entry 1 gets two senses, each with one example, with texts numbered by sense: definition-1, sentence-2... */
async function openEntryWithTwoSenses(page: Page): Promise<{projectPage: DemoProjectPage; entryId: string}> {
  const projectPage = new DemoProjectPage(page);
  await projectPage.goto();
  const entryId = await projectPage.api.getEntryIdAtIndex(1);
  await page.evaluate(async (id) => {
    const api = window.__PLAYWRIGHT_UTILS__.demoApi;
    const before = (await api.getEntry(id))!;
    function sense(n: number) {
      const senseId = crypto.randomUUID();
      return {
        id: senseId,
        entryId: id,
        gloss: {en: `gloss-${n}`},
        definition: {en: {spans: [{text: `definition-${n}`, ws: 'en'}]}},
        partOfSpeechId: undefined,
        semanticDomains: [],
        exampleSentences: [{
          id: crypto.randomUUID(),
          senseId,
          sentence: {seh: {spans: [{text: `sentence-${n}`, ws: 'seh'}]}},
          translations: [],
          reference: undefined,
        }],
        pictures: [],
      };
    }
    await api.updateEntry(before, {...before, senses: [sense(1), sense(2)]});
  }, entryId);
  await projectPage.entriesList.selectEntryByIndex(1);
  await projectPage.entryView.waitForEntryLoaded();
  return {projectPage, entryId};
}

async function typeUnsaved(page: Page, fieldId: string, text: string) {
  const field = page.locator(`[data-field-id="${fieldId}"] [contenteditable="true"]`).filter({hasText: text});
  await field.click();
  await page.keyboard.press('End');
  await page.keyboard.type('-unsaved');
  await expect(field).toHaveText(`${text}-unsaved`);
  return field.elementHandle();
}

// A field can be mounted anew before a locator sees it gone, so watch the node itself.
async function expectRemoved(field: Awaited<ReturnType<typeof typeUnsaved>>) {
  await expect.poll(() => field.evaluate((el) => el.isConnected)).toBe(false);
}

async function recordEdits(page: Page) {
  await page.evaluate(() => {
    const api = window.__PLAYWRIGHT_UTILS__.demoApi;
    const updateEntry = api.updateEntry.bind(api);
    const edits: IEntry[] = [];
    Object.assign(window, {edits});
    api.updateEntry = (before, after) => {
      edits.push(after);
      return updateEntry(before, after);
    };
  });
}

/** Sent as an edit of what is deleted, which the backend drops. It must not be written into what takes its place. */
async function expectSentWithoutErrors(page: Page, projectPage: DemoProjectPage, entryId: string, pageErrors: string[], text: string, other: string) {
  await expect.poll(() => page.evaluate(() => JSON.stringify((window as unknown as {edits: IEntry[]}).edits))).toContain(`${text}-unsaved`);
  expect(pageErrors).toEqual([]);
  const saved = JSON.stringify(await projectPage.api.getEntry(entryId));
  expect(saved).not.toContain('-unsaved');
  expect(saved).toContain(`${other}"`);
}

// A sense or example deleted by a sync takes its editor with it. A field with unsaved text then committed
// against whatever sat at the old index: nothing (a TypeError), or the next object. Chromium only: its blur
// fires inside the update that removes the field.
test.describe('Removed from outside while one of its rich-text fields has unsaved text', () => {
  for (const [name, index] of [['last', 1], ['first', 0]] as const) {
    test(`the ${name} sense saves its edit to itself without an error`, async ({page}) => {
      const pageErrors = collectPageErrors(page);
      const {projectPage, entryId} = await openEntryWithTwoSenses(page);
      await recordEdits(page);
      const definition = await typeUnsaved(page, 'definition', `definition-${index + 1}`);

      await page.evaluate(async ({entryId, index}) => {
        const api = window.__PLAYWRIGHT_UTILS__.demoApi;
        const entry = (await api.getEntry(entryId))!;
        await api.deleteSense(entryId, entry.senses[index].id);
      }, {entryId, index});
      await expectRemoved(definition);

      await expectSentWithoutErrors(page, projectPage, entryId, pageErrors, `definition-${index + 1}`, `definition-${2 - index}`);
    });
  }

  test('an example saves its edit to itself without an error', async ({page}) => {
    const pageErrors = collectPageErrors(page);
    const {projectPage, entryId} = await openEntryWithTwoSenses(page);
    await recordEdits(page);
    const sentence = await typeUnsaved(page, 'sentence', 'sentence-1');

    await page.evaluate(async (entryId) => {
      const api = window.__PLAYWRIGHT_UTILS__.demoApi;
      const [sense] = (await api.getEntry(entryId))!.senses;
      await api.deleteExampleSentence(entryId, sense.id, sense.exampleSentences[0].id);
    }, entryId);
    await expectRemoved(sentence);

    await expectSentWithoutErrors(page, projectPage, entryId, pageErrors, 'sentence-1', 'sentence-2');
  });
});

test('the edit of a removed sense does not ask the backend to create the sense again', async ({page}) => {
  const {entryId} = await openEntryWithTwoSenses(page);
  await page.evaluate(() => {
    const api = window.__PLAYWRIGHT_UTILS__.demoApi;
    const updateEntry = api.updateEntry.bind(api);
    api.updateEntry = (before, after) => {
      const calls = JSON.parse(sessionStorage.getItem('test-calls') ?? '[]') as unknown[];
      sessionStorage.setItem('test-calls', JSON.stringify([...calls, [before.senses.length, after.senses.length]]));
      return updateEntry(before, after);
    };
  });
  const definition = await typeUnsaved(page, 'definition', 'definition-2');

  await page.evaluate(async (entryId) => {
    const api = window.__PLAYWRIGHT_UTILS__.demoApi;
    await api.deleteSense(entryId, (await api.getEntry(entryId))!.senses[1].id);
  }, entryId);
  await expectRemoved(definition);

  await expect.poll(() => page.evaluate(() => JSON.parse(sessionStorage.getItem('test-calls') ?? '[]') as unknown))
    .toEqual([[2, 2]]);
});

test('a sense deleted while its gloss is typed leaves the text to copy', async ({page}) => {
  const {projectPage, entryId} = await openEntryWithTwoSenses(page);
  const gloss = await projectPage.entryView.getGlossInput(1, 'Eng');
  await gloss.fill('typed-gloss');

  await page.evaluate(async (entryId) => {
    const api = window.__PLAYWRIGHT_UTILS__.demoApi;
    await api.deleteSense(entryId, (await api.getEntry(entryId))!.senses[1].id);
  }, entryId);

  const toast = page.locator('[data-sonner-toast]').filter({hasText: 'was removed or moved while you were changing it'});
  await expect(toast).toContainText('typed-gloss');
  await expect(toast).not.toContainText('definition-2');
  expect(JSON.stringify(await projectPage.api.getEntry(entryId))).not.toContain('typed-gloss');
});

test('text typed in a removed sense is reported once, also when the backend refuses it', async ({page}) => {
  const {entryId} = await openEntryWithTwoSenses(page);
  await page.evaluate(() => {
    const api = window.__PLAYWRIGHT_UTILS__.demoApi;
    api.updateEntry = () => {
      sessionStorage.setItem('test-refused', 'yes');
      return Promise.reject(new Error('Simulated refusal')); // like a FieldWorks project
    };
  });
  const definition = await typeUnsaved(page, 'definition', 'definition-2');
  await page.evaluate(async (entryId) => {
    const api = window.__PLAYWRIGHT_UTILS__.demoApi;
    await api.deleteSense(entryId, (await api.getEntry(entryId))!.senses[1].id);
  }, entryId);
  await expectRemoved(definition);
  await expect.poll(() => page.evaluate(() => sessionStorage.getItem('test-refused'))).toBe('yes');
  await page.waitForTimeout(300); // for a second message
  const toast = page.locator('[data-sonner-toast]');
  await expect(toast).toHaveCount(1);
  await expect(toast).toContainText('was removed or moved while you were changing it');
  await expect(toast).toContainText('definition-2-unsaved');
});

test('text saved and text typed in a sense while it is deleted are each reported once', async ({page}) => {
  const {entryId} = await openEntryWithTwoSenses(page);
  await page.evaluate(() => {
    const api = window.__PLAYWRIGHT_UTILS__.demoApi;
    const updateEntry = api.updateEntry.bind(api);
    // like the backend: a deleted sense stays deleted
    api.updateEntry = async (before, after) => {
      await new Promise<void>((resolve) => window.addEventListener('test-save', () => resolve(), {once: true}));
      const {senses} = (await api.getEntry(after.id))!;
      return updateEntry(before, {...after, senses: after.senses.filter(({id}) => senses.some((s) => s.id === id))});
    };
  });
  await typeUnsaved(page, 'definition', 'definition-2');
  await page.locator('[data-field-id="gloss"]').nth(1).locator('input').first().fill('typed-gloss');
  await page.evaluate(async (entryId) => {
    const api = window.__PLAYWRIGHT_UTILS__.demoApi;
    await api.deleteSense(entryId, (await api.getEntry(entryId))!.senses[1].id);
    window.dispatchEvent(new Event('test-save'));
  }, entryId);
  const toast = page.locator('[data-sonner-toast]');
  await expect(toast.filter({hasText: 'typed-gloss'})).toBeVisible();
  await page.evaluate(() => window.dispatchEvent(new Event('test-save'))); // the removed field saves too
  await page.waitForTimeout(600);
  await expect(toast.filter({hasText: 'definition-2-unsaved'})).toHaveCount(1);
  await expect(toast).toHaveCount(2);
});

test('an example is deleted although the word changed elsewhere while the question was open', async ({page}) => {
  const {projectPage, entryId} = await openEntryWithTwoSenses(page);
  await page.locator('#example1-1 + *').locator('button:has(.i-mdi-trash-can)').click();
  const dialog = page.getByRole('alertdialog');
  await expect(dialog).toBeVisible();
  await page.evaluate(async (id) => {
    const api = window.__PLAYWRIGHT_UTILS__.demoApi;
    const entry = (await api.getEntry(id))!;
    await api.updateEntry(entry, {...entry, citationForm: {seh: 'changed elsewhere'}});
  }, entryId);
  await expect(page.locator('[data-field-id="citationForm"] input').first()).toHaveValue('changed elsewhere');

  await dialog.getByRole('button', {name: /Delete/}).click();
  await expect.poll(() => projectPage.api.getEntry(entryId)).toMatchObject({senses: [{exampleSentences: []}, {exampleSentences: [{}]}]});
});
