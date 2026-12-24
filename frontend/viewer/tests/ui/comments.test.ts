import {expect, test, type Page} from '@playwright/test';
import {DemoProjectPage} from './demo-project.page';

const PHONE = {width: 360, height: 740};
function badge(page: Page) {
  return page.getByRole('button', {name: /^\d+ unread comments?$/});
}
function markAll(page: Page) {
  return page.getByRole('button', {name: 'Mark all as read'});
}

/** Comments for someone without a Lexbox account, with an unread one on each of the first words. */
async function openDemo(page: Page, unread = 0) {
  const projectPage = new DemoProjectPage(page);
  await projectPage.goto();
  await page.evaluate(async (count) => {
    const {demoApi, setupComments} = window.__PLAYWRIGHT_UTILS__;
    const entries = await demoApi.getEntries({count: 10, offset: 0, order: {field: 'Headword', writingSystem: 'default', ascending: true}} as never);
    await setupComments(entries.slice(0, count).map(e => e.id));
  }, unread);
  return projectPage;
}

test.describe('Mark all as read', () => {
  for (const viewport of [undefined, PHONE]) {
    test(`clears every unread comment and the filter${viewport ? ' on a phone' : ''}`, async ({page}) => {
      if (viewport) await page.setViewportSize(viewport);
      await openDemo(page, 3);
      await expect(badge(page)).toHaveText('3');
      await expect(markAll(page)).toBeHidden();

      await badge(page).click();
      await expect(markAll(page)).toBeInViewport({ratio: 1});
      await markAll(page).click();
      const dialog = page.getByRole('alertdialog', {name: 'Mark all comments as read?'});
      await expect(dialog).toContainText('3 unread comments in the whole project');
      await expect(dialog).toBeFocused();
      await dialog.getByRole('button', {name: 'Mark all as read'}).click();

      await expect(page.getByText('All comments marked as read')).toBeVisible();
      await expect(dialog).toBeHidden();
      await expect(markAll(page)).toBeHidden();
      await expect(badge(page)).toBeHidden();
      await expect(page.getByRole('button', {name: 'Headword'})).toBeFocused();
    });
  }

  test('also clears the dot of the open word, and leaves its comments open', async ({page}) => {
    const {entriesList} = await openDemo(page, 2);
    await entriesList.entryRows.first().click();
    await expect(page.getByRole('button', {name: 'Comments, 1 unread'})).toBeVisible();
    await badge(page).click();
    await expect(page.getByRole('heading', {name: 'Comments'})).toBeVisible();

    await markAll(page).click();
    await page.getByRole('alertdialog').getByRole('button', {name: 'Mark all as read'}).click();

    await expect(page.getByRole('button', {name: 'Comments', exact: true})).toBeVisible();
    await expect(page.getByRole('heading', {name: 'Comments'})).toBeVisible();
  });

  test('changes nothing when cancelled', async ({page}) => {
    await openDemo(page, 2);
    await badge(page).click();
    await markAll(page).click();
    await page.keyboard.press('Escape');
    await expect(page.getByRole('alertdialog')).toBeHidden();
    await expect(markAll(page)).toBeFocused();
    await expect(badge(page)).toHaveText('2');
    await expect(badge(page)).toHaveAttribute('aria-pressed', 'true');
  });

  test('counts again before asking, as opened conversations are read already', async ({page}) => {
    await openDemo(page, 2);
    await badge(page).click();
    await expect(markAll(page)).toBeVisible();
    await page.evaluate(() => window.__PLAYWRIGHT_UTILS__.demoApi.markCommentThreadRead('thread-0'));
    await markAll(page).click();
    await expect(page.getByRole('alertdialog')).toContainText('1 unread comment in');
    await page.keyboard.press('Escape');
    await expect(page.getByRole('alertdialog')).toBeHidden();

    // With nothing left to ask about, nothing may be written: a comment could arrive after the count.
    await page.evaluate(async () => {
      const {demoApi} = window.__PLAYWRIGHT_UTILS__;
      await demoApi.markCommentThreadRead('thread-1');
      demoApi.markAllCommentsRead = () => Promise.reject(new Error('must not be called'));
    });
    await markAll(page).click();
    await expect(markAll(page)).toBeHidden();
    await expect(page.getByRole('alertdialog')).toBeHidden();
    await expect(badge(page)).toBeHidden();
    await expect(page.getByText('must not be called')).toBeHidden();
  });

  test('shows an error and keeps the filter when counting fails', async ({page}) => {
    await openDemo(page, 1);
    await badge(page).click();
    await expect(markAll(page)).toBeVisible();
    // The count has to be 0 before it fails: then the button could take the old number for "nothing left"
    await page.evaluate(() => window.__PLAYWRIGHT_UTILS__.demoApi.markCommentThreadRead('thread-0'));
    await markAll(page).evaluate((button) => {
      const {demoApi} = window.__PLAYWRIGHT_UTILS__;
      demoApi.countUnreadComments = () => Promise.reject(new Error('count failed'));
      (button as HTMLElement).click();
    });
    await expect(page.getByText('count failed')).toBeVisible();
    await expect(page.getByRole('alertdialog')).toBeHidden();
    await expect(badge(page)).toHaveAttribute('aria-pressed', 'true');
  });
});

test.describe('Without a Lexbox account', () => {
  function nameDialog(page: Page) {
    return page.getByRole('dialog', {name: 'Your name'});
  }
  function newComment(page: Page) {
    return page.getByPlaceholder('Start a conversation…');
  }

  async function openComments(page: Page, unread = 0) {
    const {entriesList} = await openDemo(page, unread);
    await entriesList.entryRows.first().click();
    await page.getByRole('button', {name: /^Comments/}).click();
  }

  test('asks for a name once, when the first comment is sent', async ({page}) => {
    await openComments(page);
    await page.getByRole('button', {name: 'Start a conversation'}).click();
    await newComment(page).fill('Is this a noun?');
    await expect(nameDialog(page)).toBeHidden();
    await page.getByRole('button', {name: 'Comment', exact: true}).click();

    await nameDialog(page).getByRole('textbox').fill('Ann Example');
    await nameDialog(page).getByRole('button', {name: 'Continue'}).click();
    await expect(page.getByText('Is this a noun?')).toHaveCount(1);
    await expect(page.getByText('Ann Example').first()).toBeVisible();
    await expect(page.getByRole('button', {name: 'Edit'})).toBeVisible();

    // the initials on the conversation, its comment and the box for a reply
    await expect(page.getByText('AE', {exact: true})).toHaveCount(3);

    await page.getByPlaceholder('Reply…').fill('It is.');
    await page.getByPlaceholder('Reply…').press('Control+Enter');
    await expect(page.getByPlaceholder('Reply…')).toHaveValue('');
    await expect(page.getByText('It is.')).toBeVisible();
    await expect(nameDialog(page)).toBeHidden();
  });

  test('keeps the text when no name is given', async ({page}) => {
    await openComments(page, 1);
    await page.getByRole('button', {name: 'Conversation', exact: true}).click();
    await newComment(page).fill('half');
    await page.getByRole('button', {name: 'Comment', exact: true}).click();
    await nameDialog(page).getByRole('button', {name: 'Cancel'}).click();
    await expect(nameDialog(page)).toBeHidden();
    await expect(newComment(page)).toHaveValue('half');
    await page.getByRole('button', {name: 'Cancel'}).click();

    await page.getByRole('button', {name: 'Is this right? (0)'}).click();
    await page.getByPlaceholder('Reply…').fill('a reply');
    await page.getByPlaceholder('Reply…').press('Control+Enter');
    await nameDialog(page).getByRole('button', {name: 'Cancel'}).click();
    await expect(nameDialog(page)).toBeHidden();
    await expect(page.getByPlaceholder('Reply…')).toHaveValue('a reply');
    await expect(page.getByRole('button', {name: 'Edit'})).toHaveCount(0);
  });

  test('does not send a reply that is cancelled while the name is looked up', async ({page}) => {
    await openComments(page, 1);
    await page.getByRole('button', {name: 'Is this right? (0)'}).click();
    await page.evaluate(() => {
      const {demoApi} = window.__PLAYWRIGHT_UTILS__;
      const getCommentAuthor = demoApi.getCommentAuthor.bind(demoApi);
      demoApi.getCommentAuthor = async () => {
        await new Promise((resolve) => window.addEventListener('lookup-done', resolve, {once: true}));
        return {...(await getCommentAuthor())!, needsName: false};
      };
    });
    const reply = page.getByPlaceholder('Reply…');
    await reply.fill('cancelled');
    await reply.press('Control+Enter');
    await page.getByRole('button', {name: 'Cancel'}).click();
    await expect(reply).toHaveValue('');
    await page.evaluate(() => window.dispatchEvent(new Event('lookup-done')));
    // sending works again afterwards, and only sends the new text
    await reply.fill('sent');
    await reply.press('Control+Enter');
    await page.evaluate(() => window.dispatchEvent(new Event('lookup-done')));
    await expect(page.getByText('sent', {exact: true})).toBeVisible();
    await expect(page.getByText('cancelled')).toBeHidden();
  });
});
