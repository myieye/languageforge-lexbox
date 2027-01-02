import {expect, test, type Locator} from '@playwright/test';

async function numbers(locator: Locator): Promise<number[]> {
  return ((await locator.innerText()).match(/[\d,.]+/g) ?? []).map(n => parseInt(n.replace(/\D/g, ''), 10));
}

// The demo API only emulates the part of speech task's filter, so that's the one whose counts can be compared.
test('dashboard part of speech stat agrees with the task it links to; translation rows link to theirs', async ({page}) => {
  await page.goto('/testing/project-view/dashboard');
  const posCard = page.getByRole('link', {name: /Words with a part of speech for every meaning/});
  await expect(posCard).toContainText(/%/);
  const [, posFilled, posTotal] = await numbers(posCard);
  const translationRow = page.getByRole('link', {name: /^Example translations/}).first();
  await expect(translationRow).toContainText('/');
  const translationTaskId = new URL((await translationRow.getAttribute('href'))!, page.url()).searchParams.get('taskId');
  expect(translationTaskId).toMatch(/^example-translation-/);

  await posCard.click();
  await expect(page).toHaveURL(/taskId=missing-part-of-speech/);

  await page.getByRole('button', {name: 'Back to tasks'}).click();
  const posTask = page.locator('[data-task-id="missing-part-of-speech"]');
  await expect(posTask).toContainText(/\d+ (entries|words) to go/);
  expect((await numbers(posTask.getByText(/to go/)))[0]).toBe(posTotal - posFilled);
});

test('read-only dashboard has no task links', async ({page}) => {
  await page.goto('/testing/project-view/dashboard');
  await page.waitForFunction(() => window.__PLAYWRIGHT_UTILS__?.setWrite);
  await page.evaluate(() => window.__PLAYWRIGHT_UTILS__.setWrite(false));
  await expect(page.getByRole('button', {name: 'Tasks'})).toBeHidden();
  await expect(page.getByText('Words with a part of speech for every meaning')).toBeVisible();
  await expect(page.getByText(/^Example translations/).first()).toBeVisible();
  await expect(page.getByRole('link', {name: /Words with|^(Example|Gloss|Definition|Word|Display as)/})).toHaveCount(0);
});

test('the dashboard uses the words of the view', async ({page}) => {
  await page.goto('/testing/project-view/dashboard');
  await expect(page.getByText('Words with meanings')).toBeVisible();
  await expect(page.getByText('Total words')).toBeVisible();
  await expect(page.getByText(/^Word(?!s)/).first()).toBeVisible();
  await expect(page.getByText(/^Display as/).first()).toBeVisible();
  await expect(page.locator('body')).not.toContainText(/entries|senses|lexeme|citation|vernacular|analysis|writing system/i);

  await page.getByRole('button', {name: 'Browse'}).click();
  await page.locator('button:has(.i-mdi-layers)').first().click();
  await page.getByRole('radio', {name: 'FieldWorks Classic'}).click();
  await page.keyboard.press('Escape');
  await page.getByRole('button', {name: 'Dashboard'}).click();
  await expect(page.getByText('Entries with senses')).toBeVisible();
  await expect(page.getByText('Total entries')).toBeVisible();
  await expect(page.getByText(/^Lexeme form/).first()).toBeVisible();
  await expect(page.getByText(/^Citation form/).first()).toBeVisible();
});
