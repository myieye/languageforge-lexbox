import {expect, test} from '@playwright/test';
import {DemoProjectPage} from './demo-project.page';

test('someone without an account can comment, and change that comment', async ({page}) => {
  const projectPage = new DemoProjectPage(page);
  await projectPage.goto();
  await page.evaluate(() => window.__PLAYWRIGHT_UTILS__.enableComments('anonymous:device'));
  const {headword} = await projectPage.api.getEntryAtIndex(15);
  await projectPage.selectEntryByFilter(headword);
  await page.getByRole('button', {name: /^Comments/}).click();
  await page.getByRole('button', {name: 'Conversation', exact: true}).click();
  await page.getByPlaceholder('Start a conversation…').fill('question');
  await page.getByRole('button', {name: 'Comment', exact: true}).click();
  await expect(page.getByText('question')).toBeVisible();
  await expect(page.getByRole('button', {name: 'Edit', exact: true})).toBeVisible();
});
