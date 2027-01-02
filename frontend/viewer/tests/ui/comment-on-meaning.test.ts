import {expect, test, type Page} from '@playwright/test';
import {ViewBase} from '$lib/dotnet-types/generated-types/MiniLcm/Models/ViewBase';
import {STORAGE_KEY as RELEASE_CHANNEL_KEY} from '../../src/lib/feature-flags/feature-flags';
import {DemoProjectPage} from './demo-project.page';

const entryId = 'c0000000-0000-4000-8000-000000000001';
const ids = {
  house: 'c0000000-0000-4000-8000-000000000011',
  roof: 'c0000000-0000-4000-8000-000000000012',
  example: 'c0000000-0000-4000-8000-000000000021',
};
const sizes = {desktop: {width: 1280, height: 720}, phone: {width: 360, height: 640}};

/** Starting one is behind a flag. The other tests run without it, as in a released app. */
const canStart = {tag: '@can-start'};

test.describe('Comments on a meaning or example', () => {
  let projectPage: DemoProjectPage;

  test.beforeEach(async ({page}, {tags}) => {
    if (tags.includes(canStart.tag)) await page.addInitScript((key) => localStorage.setItem(key, 'comment-on-meaning'), RELEASE_CHANNEL_KEY);
    projectPage = new DemoProjectPage(page);
    await projectPage.goto();
    await page.evaluate(async ({entryId, ids}) => {
      await window.__PLAYWRIGHT_UTILS__.enableComments();
      const api = window.__PLAYWRIGHT_UTILS__.demoApi;
      // Of an existing word, for the fields that don't matter here
      const some = (await api.getEntries({offset: 0, count: 200} as never)).find(e => e.senses[0]?.exampleSentences.length)!;
      const sense = {...some.senses[0], entryId, definition: {}, exampleSentences: []};
      const example = {...some.senses[0].exampleSentences[0], id: ids.example, senseId: ids.house, sentence: {seh: {spans: [{ws: 'seh', text: 'I built it'}]}}};
      await api.createEntry({
        ...some, id: entryId, lexemeForm: {seh: 'aaacomments'}, citationForm: {}, components: [], complexForms: [],
        senses: [
          {...sense, id: ids.house, gloss: {en: 'house'}, exampleSentences: [example]},
          {...sense, id: ids.roof, gloss: {en: 'roof'}},
        ],
      }, {} as never);
    }, {entryId, ids});
  });

  const open = () => projectPage.selectEntryByFilter('aaacomments');
  const box = (page: Page) => page.getByPlaceholder('Start a conversation...');
  const reply = (page: Page) => page.getByPlaceholder('Reply...').filter({visible: true});
  const send = (page: Page) => page.getByRole('button', {name: 'Comment', exact: true});
  const heading = (page: Page, name: string) => page.getByRole('heading', {name, level: 3, exact: true});
  const row = (page: Page, text: string) => page.getByRole('button', {name: new RegExp(text)});
  const badge = (page: Page) => page.getByRole('button', {name: /^\d+ unread comments?$/});

  /** As if synced from someone else. */
  const arrive = (page: Page, subjectType: 'Entry' | 'Sense' | 'ExampleSentence', subjectId: string, text: string) =>
    page.evaluate(async ({subjectType, subjectId, text}) => {
      const now = new Date().toISOString();
      const [threadId, commentId] = [crypto.randomUUID(), crypto.randomUUID()];
      const api = window.__PLAYWRIGHT_UTILS__.demoApi;
      await api.createCommentThread(
        {id: threadId, subjectId, subjectType: subjectType as never, status: 'Open' as never, authorId: 'someone', createdAt: now, updatedAt: now},
        {id: commentId, commentThreadId: threadId, text, authorId: 'someone', authorName: 'Someone', createdAt: now, updatedAt: now});
      await api.markCommentsUnread([commentId]);
      return threadId;
    }, {subjectType, subjectId, text});
  const subjects = (page: Page) => page.evaluate(async (entryId) =>
    (await window.__PLAYWRIGHT_UTILS__.demoApi.getEntryComments(entryId)).threads.map(t => [t.subjectType, t.subjectId, t.comments![0].text]), entryId);

  for (const [size, viewport] of Object.entries(sizes)) {
    test(`are started from the meaning, and say what they are about (${size})`, canStart, async ({page}) => {
      await page.setViewportSize(viewport);
      await open();
      await page.getByRole('button', {name: 'Comment on meaning 2'}).click();
      await expect(box(page)).toBeFocused();
      await expect(page.getByText('About: Meaning 2: roof')).toBeVisible();
      // on a phone the comments take half of the screen, but not from the meaning they are about
      const meaning = page.getByRole('button', {name: 'Comment on meaning 2'});
      await expect(meaning).toBeInViewport();
      if (size === 'phone') await expect.poll(async () => (await meaning.boundingBox())!.y).toBeLessThan(120);
      await box(page).fill('or is it a ceiling?');
      await send(page).click();
      await expect(heading(page, 'Meaning 2: roof')).toBeVisible();
      await expect(box(page)).toBeHidden();

      await page.getByRole('button', {name: 'Comment on example 1'}).click();
      await expect(page.getByText('About: Meaning 1, example 1: I built it')).toBeVisible();
      await box(page).fill('who built it?');
      await send(page).click();
      await expect(heading(page, 'Meaning 1, example 1: I built it')).toBeVisible();

      await page.getByRole('button', {name: 'Start a conversation', exact: true}).first().click();
      await expect(page.getByText('About: Whole word')).toBeVisible();
      await box(page).fill('on the word');
      await send(page).click();
      await expect(page.getByRole('heading', {level: 3}).filter({hasText: /word|Meaning \d.*:/})).toHaveText(
        ['Whole word', 'Meaning 1, example 1: I built it', 'Meaning 2: roof']);

      expect(await subjects(page)).toEqual(expect.arrayContaining([
        ['Sense', ids.roof, 'or is it a ceiling?'], ['ExampleSentence', ids.example, 'who built it?'], ['Entry', entryId, 'on the word']]));
      await expect(page.getByRole('button', {name: 'Comments on meaning 2, 1 open conversation', exact: true})).toBeVisible();
      await expect(page.getByRole('button', {name: 'Comment on meaning 1'})).toBeVisible();
    });

    test(`that are unread are found, read and counted with the word (${size})`, async ({page}) => {
      await page.setViewportSize(viewport);
      await arrive(page, 'ExampleSentence', ids.example, 'about the example');
      await arrive(page, 'Sense', ids.roof, 'about the roof');
      await expect(badge(page)).toHaveAccessibleName('2 unread comments');
      await badge(page).click();
      await expect(projectPage.entriesList.entryRows).toHaveCount(1);
      await projectPage.entriesList.entryRows.first().click();
      await expect(page.getByRole('button', {name: 'Comments, 2 unread'})).toBeVisible();
      const onMeaning = page.getByRole('button', {name: /^Comments on meaning 2/});
      await expect(onMeaning).toHaveAccessibleName('Comments on meaning 2, 1 open conversation, 1 unread comment');

      await onMeaning.click();
      await expect(heading(page, 'Meaning 2: roof')).toBeFocused();
      await expect(box(page)).toBeHidden();
      await expect(page.getByRole('button', {name: 'Comments, 2 unread'})).toBeVisible(); // only opening one reads it
      await row(page, 'about the roof').click();
      await expect(reply(page)).toBeVisible();
      await expect(onMeaning).toHaveAccessibleName('Comments on meaning 2, 1 open conversation');
      await expect(page.getByRole('button', {name: 'Comments, 1 unread'})).toBeVisible();
      if (size === 'phone') await expect(page.getByText('Meaning 2: roof')).toBeVisible();

      // from the conversation that fills the panel on a phone to another one
      await page.getByRole('button', {name: /^Comments on example 1/}).click();
      await expect(heading(page, 'Meaning 1, example 1: I built it')).toBeFocused();
    });
  }

  test("can't be started in a released app, but are read, answered and resolved there", async ({page}) => {
    await arrive(page, 'Sense', ids.roof, 'about the roof');
    await open();
    const onMeaning = page.getByRole('button', {name: /^Comments on meaning 2/});
    await expect(onMeaning).toHaveAccessibleName('Comments on meaning 2, 1 open conversation, 1 unread comment');
    await expect(page.getByRole('button', {name: /^Comment on /})).toBeHidden();

    await onMeaning.click();
    await expect(heading(page, 'Meaning 2: roof')).toBeFocused();
    await expect(page.getByRole('button', {name: /^Start a conversation: /})).toBeHidden();
    await row(page, 'about the roof').click();
    await reply(page).fill('fixed it');
    await page.getByRole('button', {name: 'Reply', exact: true}).click();
    await expect(page.getByText('fixed it')).toBeVisible();
    await page.getByRole('button', {name: 'Resolve', exact: true}).click();

    await expect(onMeaning).toHaveAccessibleName('Comments on meaning 2');
    await expect(page.getByText('fixed it')).toBeHidden();
    await onMeaning.click();
    await expect(page.getByText('fixed it')).toBeVisible();
    await expect(box(page)).toBeHidden();

    await page.getByRole('button', {name: 'Start a conversation', exact: true}).first().click();
    await expect(page.getByText('About: Whole word')).toBeVisible();
    await box(page).fill('on the word');
    await send(page).click();
    await expect(box(page)).toBeHidden();
    expect((await subjects(page)).map(([type]) => type).sort()).toEqual(['Entry', 'Sense']);
  });

  test('stay with the word when the meaning is deleted, and can still be answered', async ({page}) => {
    await arrive(page, 'Sense', ids.house, 'is this right?');
    await arrive(page, 'ExampleSentence', ids.example, 'and this?');
    await open();
    await page.getByRole('button', {name: /^Comments on meaning 1/}).click();
    await expect(heading(page, 'Meaning 1: house')).toBeVisible();

    await page.evaluate(({entryId, id}) => window.__PLAYWRIGHT_UTILS__.demoApi.deleteSense(entryId, id), {entryId, id: ids.house});

    await expect(heading(page, 'Deleted meaning: house')).toBeVisible();
    await expect(heading(page, 'Deleted example: I built it')).toBeVisible();
    await expect(heading(page, 'Deleted meaning: house').getByRole('button')).toBeHidden(); // nowhere to go
    await expect(page.getByRole('button', {name: /^Start a conversation: Deleted/})).toBeHidden();
    await expect(badge(page)).toHaveAccessibleName('2 unread comments');
    await expect(page.getByRole('button', {name: 'Comments, 2 unread'})).toBeVisible();
    await row(page, 'is this right').click();
    await reply(page).fill('gone now');
    await page.getByRole('button', {name: 'Reply', exact: true}).click();
    await expect(page.getByText('gone now')).toBeVisible();
  });

  test('still say what they were about when the meaning is deleted here', async ({page}) => {
    await arrive(page, 'Sense', ids.house, 'is this right?');
    await open();
    await page.getByRole('button', {name: /^Comments on meaning 1/}).click();
    await expect(heading(page, 'Meaning 1: house')).toBeVisible();
    await page.locator('button:has(.i-mdi-trash-can)').first().click();
    await page.getByRole('alertdialog').getByRole('button', {name: /^Delete/}).click();
    await expect(heading(page, 'Deleted meaning: house')).toBeVisible();
  });

  test('keep their text when the meaning is deleted while writing', canStart, async ({page}) => {
    await open();
    await page.getByRole('button', {name: 'Comment on meaning 1'}).click();
    await box(page).fill('half a thought');
    await page.evaluate(({entryId, id}) => window.__PLAYWRIGHT_UTILS__.demoApi.deleteSense(entryId, id), {entryId, id: ids.house});
    await expect(page.getByText('About: Deleted meaning')).toBeVisible();
    await expect(box(page)).toHaveValue('half a thought');
    await send(page).click();
    await expect(heading(page, 'Deleted meaning: house')).toBeVisible();
    expect(await subjects(page)).toEqual([['Sense', ids.house, 'half a thought']]);
  });

  for (const [size, viewport] of Object.entries(sizes)) {
    test(`keep the keyboard focus after sending and cancelling (${size})`, canStart, async ({page}) => {
      await page.setViewportSize(viewport);
      await open();
      const onMeaning = page.getByRole('button', {name: 'Comment on meaning 2'});
      await onMeaning.focus();
      await page.keyboard.press('Enter');
      await expect(box(page)).toBeFocused();
      await page.getByRole('button', {name: 'Cancel', exact: true}).focus();
      await page.keyboard.press('Enter');
      await expect(box(page)).toBeHidden();
      await expect(onMeaning).toBeFocused();

      await page.keyboard.press('Enter');
      await box(page).fill('from the keyboard');
      await send(page).focus();
      await page.keyboard.press('Enter');
      await expect(box(page)).toBeHidden();
      await expect(page.locator('[data-thread-id] button[aria-expanded]').first()).toBeFocused();
      await expect(page.locator('[data-thread-id]')).toContainText('from the keyboard');
    });
  }

  test('have a draft for each meaning', canStart, async ({page}) => {
    await open();
    await page.getByRole('button', {name: 'Comment on meaning 1'}).click();
    await box(page).fill('about the house');
    await page.getByRole('button', {name: 'Comment on meaning 2'}).click();
    await expect(box(page)).toHaveValue('');
    await expect(box(page)).toBeFocused();
    await box(page).fill('about the roof');
    await page.getByRole('button', {name: 'Draft Meaning 1: house'}).click();
    await expect(page.getByText('About: Meaning 1: house')).toBeVisible();
    await expect(box(page)).toHaveValue('about the house');
    await send(page).click();
    await expect(box(page)).toBeHidden();
    await page.getByRole('button', {name: 'Draft Meaning 2: roof'}).click();
    await expect(box(page)).toHaveValue('about the roof');
    await page.getByRole('button', {name: 'Cancel', exact: true}).click();
    await expect(page.getByText('Draft', {exact: true})).toBeHidden();
    expect(await subjects(page)).toEqual([['Sense', ids.house, 'about the house']]);
  });

  test('can be reached on a small phone with several drafts', canStart, async ({page}) => {
    await page.setViewportSize({width: 320, height: 568});
    await arrive(page, 'Sense', ids.roof, 'about the roof');
    await open();
    for (const name of ['Comment on meaning 1', 'Comment on example 1']) {
      await page.getByRole('button', {name}).click();
      await box(page).fill(name);
    }
    await page.getByRole('button', {name: 'Start a conversation', exact: true}).first().click();
    await box(page).fill('about the word');
    await expect(page.getByRole('button', {name: /^Draft /})).toHaveCount(2);

    const {x} = (await box(page).boundingBox())!;
    const end = async () => (await row(page, 'about the roof').boundingBox())!;
    await page.mouse.move(x + 20, 565); // where the drafts begin
    await page.mouse.wheel(0, 2000);
    await expect.poll(async () => { const {y, height} = await end(); return y + height; }).toBeLessThanOrEqual(568);
  });

  test('can be written with a role that may only comment, and only read without it', canStart, async ({page}) => {
    await page.evaluate(async () => {
      await window.__PLAYWRIGHT_UTILS__.setWrite(false);
      await window.__PLAYWRIGHT_UTILS__.enableComments();
    });
    await open();
    await page.getByRole('button', {name: 'Comment on meaning 1'}).click();
    await box(page).fill('from a commenter');
    await send(page).click();
    await expect(heading(page, 'Meaning 1: house')).toBeVisible();
    await page.getByRole('button', {name: 'Comments', exact: true}).click();
    await expect(heading(page, 'Meaning 1: house')).toBeHidden();

    await page.evaluate(async () => {
      const api = window.__PLAYWRIGHT_UTILS__.demoApi;
      const features = await api.supportedFeatures();
      api.supportedFeatures = () => Promise.resolve({...features, write: false, commentWrite: false});
      await window.__PLAYWRIGHT_UTILS__.enableComments();
    });
    await expect(page.getByRole('button', {name: 'Comment on meaning 2'})).toBeHidden();
    await page.getByRole('button', {name: /^Comments on meaning 1/}).click();
    await expect(heading(page, 'Meaning 1: house')).toBeFocused();
    await expect(box(page)).toBeHidden();
    await expect(page.getByRole('button', {name: /Start a conversation|^Conversation$/})).toBeHidden();
  });

  test('that were resolved are shown to people who can only read', async ({page}) => {
    const threadId = await arrive(page, 'Sense', ids.roof, 'settled');
    await page.evaluate(async (threadId) => {
      const api = window.__PLAYWRIGHT_UTILS__.demoApi;
      await api.setCommentThreadStatus(threadId, 'Closed' as never);
      const features = await api.supportedFeatures();
      api.supportedFeatures = () => Promise.resolve({...features, write: false, commentWrite: false});
      await window.__PLAYWRIGHT_UTILS__.enableComments();
    }, threadId);
    await open();
    await page.getByRole('button', {name: /^Comments on meaning 2/}).click();
    await expect(row(page, 'settled')).toBeVisible();
    await expect(row(page, 'settled')).toHaveAccessibleName(/^\S+ Meaning 2: roof/);
  });

  test('that are unread in a resolved conversation are shown, not hidden behind a new one', canStart, async ({page}) => {
    const threadId = await arrive(page, 'Sense', ids.roof, 'answered after it was resolved');
    await page.evaluate((id) => window.__PLAYWRIGHT_UTILS__.demoApi.setCommentThreadStatus(id, 'Closed' as never), threadId);
    await open();
    await page.getByRole('button', {name: 'Comments, 1 unread'}).click();
    await expect(page.getByRole('button', {name: '1 resolved'}).getByLabel('Unread')).toBeVisible();

    const onMeaning = page.getByRole('button', {name: /^Comments on meaning 2/});
    await onMeaning.click();
    await expect(box(page)).toBeHidden();
    await row(page, 'answered after').click();
    await expect(onMeaning).toHaveAccessibleName('Comments on meaning 2');
    await expect(page.getByRole('button', {name: 'Comments', exact: true})).toBeVisible();
    await expect(page.getByRole('button', {name: '1 resolved'}).getByLabel('Unread')).toBeHidden();

    // read, so now it is about something new
    await onMeaning.click();
    await expect(box(page)).toBeFocused();
  });

  test('come along unread with a meaning that is moved to the open word', async ({page}) => {
    await arrive(page, 'Sense', ids.roof, 'about the roof');
    const other = await projectPage.api.getEntryAtIndex(15);
    await projectPage.selectEntryByFilter(other.headword);
    await expect(page.getByRole('button', {name: 'Comments', exact: true})).toBeVisible();

    await page.evaluate(async ({from, to, senseId}) => {
      const api = window.__PLAYWRIGHT_UTILS__.demoApi;
      const [source, target] = [(await api.getEntry(from))!, (await api.getEntry(to))!];
      const sense = source.senses.find(s => s.id === senseId)!;
      await api.updateEntry(source, {...source, senses: source.senses.filter(s => s !== sense)});
      await api.updateEntry(target, {...target, senses: [...target.senses, {...sense, entryId: to}]});
    }, {from: entryId, to: other.entryId, senseId: ids.roof});

    await expect(page.getByRole('button', {name: 'Comments, 1 unread'})).toBeVisible();
    await expect(page.getByRole('button', {name: /^Comments on meaning \d+, 1 open conversation, 1 unread comment$/})).toBeVisible();
  });

  test('lead back to the meaning, whatever its number is now', async ({page}) => {
    await arrive(page, 'Sense', ids.house, 'about the house');
    await page.setViewportSize({width: 1280, height: 400});
    await open();
    await page.getByRole('button', {name: 'Comments, 1 unread'}).click();
    await page.evaluate(async (entryId) => {
      const api = window.__PLAYWRIGHT_UTILS__.demoApi;
      const entry = (await api.getEntry(entryId))!;
      await api.updateEntry(entry, {...entry, senses: [...entry.senses].reverse()});
    }, entryId);
    await expect(heading(page, 'Meaning 2: house')).toBeVisible();
    const target = page.getByRole('heading', {name: 'Meaning 2', exact: true});
    await expect(target).not.toBeInViewport();
    await heading(page, 'Meaning 2: house').getByRole('button').click();
    await expect(target).toBeInViewport();
  });

  test('are not shown on the next word while its own are loading', async ({page}) => {
    await arrive(page, 'Sense', ids.house, 'about the house');
    await open();
    await page.getByRole('button', {name: 'Comments, 1 unread'}).click();
    await expect(heading(page, 'Meaning 1: house')).toBeVisible();
    await page.evaluate(() => { window.__PLAYWRIGHT_UTILS__.demoApi.getEntryComments = () => new Promise(() => {}); });
    const {headword} = await projectPage.api.getEntryAtIndex(15);
    await projectPage.selectEntryByFilter(headword);
    await expect(page.getByText('Loading comments...')).toBeVisible();
    await expect(page.getByText('about the house')).toBeHidden();
  });

  test('are found and read in a view that hides meanings', async ({page}) => {
    await arrive(page, 'Sense', ids.house, 'about the house');
    await page.evaluate((base) => window.__PLAYWRIGHT_UTILS__.addCustomView({
      id: crypto.randomUUID(), name: 'Words only', base, entryFields: [{fieldId: 'lexemeForm'}], senseFields: [], exampleFields: [],
    }), ViewBase.FwLite);
    await open();
    await page.getByRole('button').filter({has: page.locator('.i-mdi-layers')}).first().click();
    await page.getByRole('radio', {name: 'Words only (Lite)'}).click();
    await page.keyboard.press('Escape');
    await expect(page.getByRole('button', {name: /^Comments on meaning/})).toBeHidden();

    await page.getByRole('button', {name: 'Comments, 1 unread'}).click();
    await expect(heading(page, 'Meaning 1: house')).toBeVisible();
    await expect(heading(page, 'Meaning 1: house').getByRole('button')).toBeHidden(); // nowhere to go
    await row(page, 'about the house').click();
    await expect(page.getByRole('button', {name: 'Comments', exact: true})).toBeVisible();
  });

  test('are those of the open word, although an answer about the word before comes later', async ({page}) => {
    await arrive(page, 'Sense', ids.house, 'about the house');
    const other = await projectPage.api.getEntryAtIndex(15);
    await arrive(page, 'Entry', other.entryId, 'about the other');
    await page.evaluate((late) => {
      const w = window as unknown as {lateAnswers: number, answerLate: () => void};
      w.lateAnswers = 0;
      const released = new Promise<void>(resolve => { w.answerLate = resolve; });
      const api = window.__PLAYWRIGHT_UTILS__.demoApi;
      for (const method of ['getEntryComments', 'getUnreadCommentsForEntry'] as const) {
        const original = api[method].bind(api) as (id: string) => Promise<never>;
        api[method] = async (id: string) => {
          const answer = await original(id);
          if (id !== late) return answer;
          await released;
          setTimeout(() => w.lateAnswers++, 100);
          return answer;
        };
      }
    }, entryId);
    await open();
    await page.getByRole('button', {name: /^Comments/}).first().click();
    await projectPage.selectEntryByFilter(other.headword);
    await expect(row(page, 'about the other')).toBeVisible();
    expect(await page.evaluate(() => (window as unknown as {lateAnswers: number}).lateAnswers)).toBe(0);
    await page.evaluate(() => window.__PLAYWRIGHT_UTILS__.demoApi.markAllCommentsRead());
    await expect(page.getByRole('button', {name: 'Comments', exact: true})).toBeVisible();

    await page.evaluate(() => (window as unknown as {answerLate: () => void}).answerLate());
    await expect.poll(() => page.evaluate(() => (window as unknown as {lateAnswers: number}).lateAnswers)).toBeGreaterThanOrEqual(3);
    await expect(row(page, 'about the other')).toBeVisible();
    await expect(page.getByRole('button', {name: 'Comments', exact: true})).toBeVisible();
  });

  test('need no headings as long as all are about the word', async ({page}) => {
    await arrive(page, 'Entry', entryId, 'about the word');
    await open();
    await page.getByRole('button', {name: 'Comments, 1 unread'}).click();
    await expect(row(page, 'about the word')).toBeVisible();
    await expect(heading(page, 'Whole word')).toBeHidden();
  });

  test('do not count while their word is deleted', async ({page}) => {
    await arrive(page, 'Sense', ids.house, 'about the house');
    await expect(badge(page)).toHaveAccessibleName('1 unread comment');
    await page.evaluate((id) => window.__PLAYWRIGHT_UTILS__.demoApi.deleteEntry(id), entryId);
    await expect(badge(page)).toBeHidden();
  });
});
