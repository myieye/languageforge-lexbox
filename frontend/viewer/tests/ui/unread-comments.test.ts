import {expect, test, type Page} from '@playwright/test';
import {DemoProjectPage} from './demo-project.page';

test.describe('Unread comments', () => {
  let projectPage: DemoProjectPage;
  let entries: {entryId: string; headword: string}[];

  test.beforeEach(async ({page}) => {
    projectPage = new DemoProjectPage(page);
    await projectPage.goto();
    await page.evaluate(() => window.__PLAYWRIGHT_UTILS__.enableComments());
    entries = [await projectPage.api.getEntryAtIndex(15), await projectPage.api.getEntryAtIndex(30)];
    for (const {entryId, headword} of entries) await arrive(page, entryId, `about ${headword}`);
  });

  /** As if synced from someone else, or written in another window. */
  const arrive = (page: Page, entryId: string, text: string) => page.evaluate(async ({entryId, text}) => {
    const api = window.__PLAYWRIGHT_UTILS__.demoApi;
    const now = new Date().toISOString();
    const [threadId, commentId] = [crypto.randomUUID(), crypto.randomUUID()];
    await api.createCommentThread(
      {id: threadId, subjectId: entryId, subjectType: 'Entry' as never, status: 'Open' as never, authorId: 'someone', createdAt: now, updatedAt: now},
      {id: commentId, commentThreadId: threadId, text, authorId: 'someone', authorName: 'Someone', createdAt: now, updatedAt: now});
    await api.markCommentsUnread([commentId]);
  }, {entryId, text});

  const badge = (page: Page) => page.getByRole('button', {name: /^\d+ unread comments?$/});
  const markAll = (page: Page) => page.getByRole('button', {name: 'Mark all as read'});
  const rows = () => projectPage.entriesList.entryRows;

  for (const [size, viewport] of Object.entries({desktop: {width: 1280, height: 720}, phone: {width: 360, height: 640}})) {
    test(`can all be marked as read, and that can be undone (${size})`, async ({page}) => {
      await page.setViewportSize(viewport);
      await expect(badge(page)).toHaveAccessibleName('2 unread comments');
      await expect(markAll(page)).toBeHidden();
      await badge(page).click();
      await expect(rows()).toHaveCount(2);

      await markAll(page).click();
      await expect(page.getByText('2 comments marked as read')).toBeVisible();
      await expect(markAll(page)).toBeHidden();
      await expect(badge(page)).toBeHidden();
      await expect.poll(() => rows().count()).toBeGreaterThan(2);

      await arrive(page, entries[0].entryId, 'later');
      await expect(badge(page)).toHaveAccessibleName('1 unread comment');
      await page.getByRole('button', {name: 'Undo'}).click();
      await expect(badge(page)).toHaveAccessibleName('3 unread comments');
      await expect(badge(page)).toHaveAttribute('aria-pressed', 'true');
      await expect(rows()).toHaveCount(2);
    });
  }

  test('keep their word in the list while they are read, and the count goes down', async ({page}) => {
    await badge(page).click();
    await expect(rows()).toHaveCount(2);
    await rows().filter({hasText: entries[0].headword}).first().click();
    await page.getByRole('button', {name: /Unread/}).filter({hasText: `about ${entries[0].headword}`}).click();
    await expect(badge(page)).toHaveAccessibleName('1 unread comment');
    await page.waitForTimeout(1000); // time for a refresh of the list
    await expect(rows()).toHaveCount(2);
  });

  test('are marked as read in the open word too, and its comments stay open', async ({page}) => {
    await badge(page).click();
    await rows().filter({hasText: entries[0].headword}).first().click();
    await expect(page.getByRole('button', {name: 'Comments, 1 unread'})).toHaveAttribute('aria-pressed', 'true'); // the filter opens them
    const thread = page.getByRole('button', {name: new RegExp(`about ${entries[0].headword}`)});
    await expect(thread).toHaveAccessibleName(/Unread/);

    await markAll(page).click();

    await expect(page.getByRole('button', {name: 'Comments', exact: true})).toBeVisible();
    await expect(thread).toBeVisible();
    await expect(thread).not.toHaveAccessibleName(/Unread/);
  });

  test('can still be undone after the connection was lost', async ({page}) => {
    await badge(page).click();
    await markAll(page).click();
    const undo = page.getByRole('button', {name: 'Undo'});
    await expect(undo).toBeVisible();
    await page.evaluate(() => window.dispatchEvent(new Event('fwlite-connection-lost')));
    await undo.click();
    await page.waitForTimeout(1000); // the animation of the toast that goes
    await expect(undo).toBeVisible();
    await expect(badge(page)).toBeHidden();
    await page.evaluate(() => window.dispatchEvent(new Event('fwlite-connection-restored')));
    await undo.click();
    await expect(badge(page)).toHaveAccessibleName('2 unread comments');
  });

  test('marked as read in another window are gone here too', async ({page}) => {
    await badge(page).click();
    await expect(rows()).toHaveCount(2);
    await page.evaluate(() => window.__PLAYWRIGHT_UTILS__.demoApi.markAllCommentsRead());
    await expect(markAll(page)).toBeHidden();
    await expect(rows()).toHaveCount(0);
  });

  test('move the focus to the search, and no undo after leaving the list', async ({page}) => {
    await badge(page).click();
    await markAll(page).focus();
    await page.keyboard.press('Enter');
    await expect(page.getByText('2 comments marked as read')).toBeVisible();
    await expect(projectPage.entriesList.searchInput).toBeFocused();
    await page.getByRole('link', {name: 'Tasks'}).or(page.getByRole('button', {name: 'Tasks'})).first().click();
    await expect(page.getByText('2 comments marked as read')).toBeHidden();
  });
});
