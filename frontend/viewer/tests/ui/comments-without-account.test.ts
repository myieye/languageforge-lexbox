import {expect, test} from '@playwright/test';
import {DemoProjectPage} from './demo-project.page';

test('someone without an account is asked for a name once, can comment, and can change that comment', async ({page}) => {
  const projectPage = new DemoProjectPage(page);
  await projectPage.goto();
  await page.evaluate(() => window.__PLAYWRIGHT_UTILS__.enableComments('anonymous:device'));
  const {headword} = await projectPage.api.getEntryAtIndex(15);
  await projectPage.selectEntryByFilter(headword);
  await page.getByRole('button', {name: /^Comments/}).click();
  await page.getByRole('button', {name: 'Conversation', exact: true}).click();
  await page.getByPlaceholder('Start a conversation…').fill('question');
  await page.getByRole('button', {name: 'Comment', exact: true}).click();
  const name = page.getByRole('dialog', {name: 'Your name'});
  await name.getByRole('button', {name: 'Cancel'}).click();
  await expect(page.getByPlaceholder('Start a conversation…')).toHaveValue('question');
  await page.getByRole('button', {name: 'Comment', exact: true}).click();
  await name.getByRole('textbox').fill('Ana');
  await name.getByRole('button', {name: 'Continue'}).click();
  await expect(page.getByText('question')).toBeVisible();
  await expect(page.getByText('Ana', {exact: true})).toBeVisible();

  await page.getByPlaceholder('Reply…').fill('answer');
  await page.getByRole('button', {name: 'Reply', exact: true}).click();
  await expect(page.getByText('answer')).toBeVisible();
  await expect(name).toBeHidden();
  await expect(page.getByRole('button', {name: 'Edit', exact: true})).toHaveCount(2);
});
