import {expect, test, type Page} from '@playwright/test';

import {DemoProjectPage} from './demo-project.page';

const DISCONNECTED = 'Not saved yet: your last changes will be saved when the connection is back.';
const REFUSED = 'Some of your changes could not be saved. They are only on this screen.';

/** Refuses every save whose difference changes the lexeme form to something containing "refuse". */
async function refuseSomeSaves(page: Page) {
  await page.evaluate(() => {
    const api = window.__PLAYWRIGHT_UTILS__.demoApi;
    const updateEntry = api.updateEntry.bind(api);
    api.updateEntry = async (before, after) => {
      if (before.lexemeForm.seh !== after.lexemeForm.seh && after.lexemeForm.seh.includes('refuse')) {
        throw new Error('Simulated refusal');
      }
      // Only what differs reaches the project, as in the real backend
      const current = (await api.getEntry(after.id))!;
      const lexemeForm = before.lexemeForm.seh === after.lexemeForm.seh ? current.lexemeForm : after.lexemeForm;
      return updateEntry(before, {...after, lexemeForm});
    };
  });
}

function connection(page: Page, state: 'lost' | 'restored') {
  return page.evaluate((state) => window.dispatchEvent(new Event(`fwlite-connection-${state}`)), state);
}

function unsavedAlert(page: Page, text: string) {
  return page.getByRole('alert').filter({hasText: text});
}

test.describe('Edits that could not be saved', () => {
  let projectPage: DemoProjectPage;
  let entryId: string;
  let headword: string;
  let originalLexeme: string;

  test.beforeEach(async ({page}) => {
    projectPage = new DemoProjectPage(page);
    await projectPage.goto();
    ({entryId, headword} = await projectPage.api.getEntryWithEnglishGloss());
    originalLexeme = await projectPage.api.getEntryLexeme(entryId);
    await projectPage.selectEntryByFilter(headword);
  });

  async function openAnotherEntryAndReturn() {
    const {headword: other} = await projectPage.api.getEntryAtIndex(30);
    await projectPage.selectEntryByFilter(other);
    await projectPage.selectEntryByFilter(headword);
  }

  test('a refused change does not block later edits and can be tried again', async ({page}) => {
    await refuseSomeSaves(page);
    const lexeme = await projectPage.entryView.getLexemeInput();
    await lexeme.fill('refuse me');
    await lexeme.blur();
    await expect(unsavedAlert(page, REFUSED)).toBeVisible();

    await projectPage.entryView.editGloss('later-gloss', 0, 'Eng');
    await expect.poll(() => projectPage.api.getEntryGloss(entryId, 'en')).toBe('later-gloss');
    await projectPage.entryView.editGloss('latest-gloss', 0, 'Eng');
    await expect.poll(() => projectPage.api.getEntryGloss(entryId, 'en')).toBe('latest-gloss');

    await expect(unsavedAlert(page, REFUSED)).toBeVisible();
    await expect(lexeme).toHaveValue('refuse me');
    expect(await projectPage.api.getEntryLexeme(entryId)).toBe(originalLexeme);

    await page.getByRole('button', {name: 'Try again'}).click();
    await expect(unsavedAlert(page, REFUSED)).toBeVisible();

    await lexeme.fill('fine');
    await lexeme.blur();
    await expect.poll(() => projectPage.api.getEntryLexeme(entryId)).toBe('fine');
    await expect(unsavedAlert(page, REFUSED)).toBeHidden();
  });

  test('a refused change is still there after opening another entry', async ({page}) => {
    await refuseSomeSaves(page);
    const lexeme = await projectPage.entryView.getLexemeInput();
    await lexeme.fill('refuse me');
    await lexeme.blur();
    await expect(unsavedAlert(page, REFUSED)).toBeVisible();

    await openAnotherEntryAndReturn();

    await expect(page.getByText('are not saved yet. Open it again to save them.')).toBeVisible();
    await expect(await projectPage.entryView.getLexemeInput()).toHaveValue('refuse me');
    await expect(unsavedAlert(page, REFUSED)).toBeVisible();
  });

  test('without a connection they stay on screen and are saved when it is back', async ({page}) => {
    await connection(page, 'lost');
    await projectPage.entryView.editGloss('typed-offline', 0, 'Eng');
    await expect(unsavedAlert(page, DISCONNECTED)).toBeVisible();
    expect(await projectPage.api.getEntryGloss(entryId, 'en')).not.toBe('typed-offline');

    // a change from elsewhere must not replace what is on screen
    await page.evaluate(async (id) => {
      const api = window.__PLAYWRIGHT_UTILS__.demoApi;
      const entry = (await api.getEntry(id))!;
      await api.updateEntry(entry, structuredClone(entry));
    }, entryId);
    await page.waitForTimeout(300);
    const gloss = await projectPage.entryView.getGlossInput(0, 'Eng');
    await expect(gloss).toHaveValue('typed-offline');

    await connection(page, 'restored');
    await expect.poll(() => projectPage.api.getEntryGloss(entryId, 'en')).toBe('typed-offline');
    await expect(unsavedAlert(page, DISCONNECTED)).toBeHidden();
    await expect(gloss).toHaveValue('typed-offline');
  });

  test('a save the connection never answered is sent again', async ({page}) => {
    await page.evaluate(() => {
      const api = window.__PLAYWRIGHT_UTILS__.demoApi;
      const updateEntry = api.updateEntry.bind(api);
      api.updateEntry = () => {
        api.updateEntry = updateEntry;
        return new Promise(() => {});
      };
    });
    await projectPage.entryView.editGloss('unanswered', 0, 'Eng');
    await connection(page, 'lost');
    await expect(unsavedAlert(page, DISCONNECTED)).toBeVisible();
    await connection(page, 'restored');
    await expect.poll(() => projectPage.api.getEntryGloss(entryId, 'en')).toBe('unanswered');
    await expect(unsavedAlert(page, DISCONNECTED)).toBeHidden();
  });

  test('text still being typed counts as unsaved when the connection drops', async ({page}) => {
    const gloss = await projectPage.entryView.getGlossInput(0, 'Eng');
    await gloss.fill('half-typed');
    await connection(page, 'lost');
    await expect(unsavedAlert(page, DISCONNECTED)).toBeVisible();
    await expect(gloss).toBeFocused();
    await connection(page, 'restored');
    await expect.poll(() => projectPage.api.getEntryGloss(entryId, 'en')).toBe('half-typed');
  });

  test('changes missed while disconnected show up when the connection is back', async ({page}) => {
    await connection(page, 'lost');
    await page.evaluate(() => {
      const api = window.__PLAYWRIGHT_UTILS__.demoApi;
      const getEntry = api.getEntry.bind(api);
      api.getEntry = async (id) => ({...(await getEntry(id))!, citationForm: {seh: 'changed elsewhere'}});
    });
    await connection(page, 'restored');
    await expect(page.locator('[data-field-id="citationForm"] input').first()).toHaveValue('changed elsewhere');
  });

  test('they are put back and saved after the page reloads', async ({page}) => {
    await connection(page, 'lost');
    const gloss = await projectPage.entryView.getGlossInput(0, 'Eng');
    await gloss.fill('typed-before-reload'); // still focused

    await page.reload();

    await expect(await projectPage.entryView.getGlossInput(0, 'Eng')).toHaveValue('typed-before-reload');
    await expect.poll(() => projectPage.api.getEntryGloss(entryId, 'en')).toBe('typed-before-reload');
    expect(await page.evaluate(() => Object.keys(sessionStorage).filter((k) => k.startsWith('unsaved-entry')))).toEqual([]);
  });

  test('they do not overwrite an entry that changed before the page was back', async ({page}) => {
    await connection(page, 'lost');
    const originalGloss = await projectPage.api.getEntryGloss(entryId, 'en');
    await projectPage.entryView.editGloss('typed-before-reload', 0, 'Eng');
    await expect(unsavedAlert(page, DISCONNECTED)).toBeVisible();
    // The demo project always reloads in its first state, so age the draft instead
    await page.evaluate(() => {
      const key = Object.keys(sessionStorage).find((k) => k.startsWith('unsaved-entry'))!;
      const draft = JSON.parse(sessionStorage.getItem(key)!) as {before: {citationForm: object}};
      draft.before.citationForm = {seh: 'an older form'};
      sessionStorage.setItem(key, JSON.stringify(draft));
    });

    await page.reload();

    await expect(page.getByText('Some of your last changes here were not saved')).toBeVisible();
    await expect(page.locator('[data-sonner-toast]').getByText('typed-before-reload')).toBeVisible();
    await expect(await projectPage.entryView.getGlossInput(0, 'Eng')).toHaveValue(originalGloss);
  });

  test('an edit made during a slow save only sends what changed after it', async ({page}) => {
    await page.evaluate(() => {
      const api = window.__PLAYWRIGHT_UTILS__.demoApi;
      const updateEntry = api.updateEntry.bind(api);
      api.updateEntry = async (before, after) => {
        const calls = JSON.parse(sessionStorage.getItem('test-calls') ?? '[]') as unknown[];
        sessionStorage.setItem('test-calls', JSON.stringify([...calls, [before.lexemeForm.seh, after.lexemeForm.seh]]));
        await new Promise((resolve) => setTimeout(resolve, 700));
        return updateEntry(before, after);
      };
    });
    const lexeme = await projectPage.entryView.getLexemeInput();
    await lexeme.fill('first');
    await lexeme.blur();
    await lexeme.fill('second');
    await lexeme.blur();
    await expect.poll(() => projectPage.api.getEntryLexeme(entryId)).toBe('second');
    await expect(lexeme).toHaveValue('second');
    expect(await page.evaluate(() => JSON.parse(sessionStorage.getItem('test-calls')!) as unknown))
      .toEqual([[originalLexeme, 'first'], ['first', 'second']]);
  });
});
