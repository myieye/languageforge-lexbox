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
          components: [], complexForms: [], complexFormTypes: [], publishIn: [],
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
      const field = await open(page, '!!one');
      await countSaves(page);
      await field.pressSequentially('half a defini');
      await leave(page.getByRole('dialog'));
      await expect(page.getByRole('dialog')).toBeHidden();
      await expect.poll(() => definition(page, 0)).toEqual(saved('half a defini'));
      await expect(page.locator('body')).toHaveAttribute('data-saves', '1');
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

      await dialog.getByRole('button', {name: 'Start new'}).click();
      await expect(form).toHaveValue('');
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
    await dialog.getByRole('button', {name: /add word|create entry/i}).click();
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

  test('only opened with a search text is not kept', async ({page}) => {
    await openDialog('zzother');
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
    const add = dialog.getByRole('button', {name: /add word|create entry/i});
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
    newComment = page.getByPlaceholder('Start a conversation…');
    await projectPage.selectEntryByFilter(first.headword);
    await page.getByRole('button', {name: /^Comments/}).click();
  });

  const startButton = () => projectPage.page.getByRole('button', {name: 'Conversation', exact: true});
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
    await projectPage.waitFor();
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
    await expect(page.locator('[data-sonner-toast]').filter({hasText: 'Your comment was not sent'})).toBeVisible();
    await connection(page, 'restored');
    await expect(newComment).toHaveValue('typed once');

    await send().click();
    await expect.poll(() => threads(first.entryId)).toEqual([['typed once']]);
    await connection(page, 'lost');
    await connection(page, 'restored');
    await expect(newComment).toBeHidden();
    expect(await threads(first.entryId)).toEqual([['typed once']]);
  });

  test('replies and changed comments are kept too', async ({page}) => {
    await startButton().click();
    await newComment.fill('question');
    await send().click();
    await expect(newComment).toBeHidden();
    const reply = page.getByPlaceholder('Reply…');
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
