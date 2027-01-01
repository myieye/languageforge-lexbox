import {expect, test} from '@playwright/test';
import {DemoProjectPage} from './demo-project.page';

// As in a FieldWorks project opened directly: the demo has no history to restore it from
test('without a history the app says that a deleted meaning or example does not come back', async ({page}) => {
  const projectPage = new DemoProjectPage(page);
  await projectPage.goto();
  await projectPage.selectEntryByFilter('ambuka');
  for (const name of ['Meaning', 'Example']) {
    const heading = page.getByRole('heading', {name: new RegExp(`^${name}`)}).first();
    await heading.locator('..').getByRole('button').last().click();
    await expect(page.getByRole('alertdialog')).toContainText("This can't be undone in this project.");
    await page.getByRole('alertdialog').getByRole('button', {name: "Don't delete"}).click();
    await expect(page.getByRole('alertdialog')).toBeHidden();
  }
});
