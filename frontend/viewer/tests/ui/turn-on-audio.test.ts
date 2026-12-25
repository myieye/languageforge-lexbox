import {expect, test, type Page} from '@playwright/test';
import {UserProjectRole} from '$lib/dotnet-types/generated-types/LcmCrdt/UserProjectRole';
import {ViewBase} from '$lib/dotnet-types/generated-types/MiniLcm/Models/ViewBase';
import {DemoProjectPage} from './demo-project.page';

async function openWord(page: Page, {role = UserProjectRole.Manager, removeAudio = true} = {}) {
  const projectPage = new DemoProjectPage(page);
  await projectPage.goto();
  await page.evaluate((role) => window.__PLAYWRIGHT_UTILS__.setProjectRole(role), role);
  if (removeAudio) await page.evaluate(() => window.__PLAYWRIGHT_UTILS__.removeAudio());
  await projectPage.entriesList.entryRows.first().click();
  const word = page.locator('[data-field-id="lexemeForm"]').first();
  await expect(word.getByRole('textbox').first()).toBeVisible();
  return word;
}

const dialog = (page: Page) => page.getByRole('dialog', {name: 'Turn on audio for this project?'});
const vernacularIds = (page: Page) => page.evaluate(async () =>
  (await window.__PLAYWRIGHT_UTILS__.demoApi.getWritingSystems()).vernacular.map((ws) => ws.wsId));

async function openViewOptions(page: Page) {
  await page.getByRole('button').filter({has: page.locator('.i-mdi-layers')}).last().click();
}

test('a manager turns on audio from a word, and unsaved text stays', async ({page}) => {
  const word = await openWord(page);
  const before = await vernacularIds(page);
  await word.getByRole('textbox').first().fill('typed before');

  await word.getByRole('button', {name: 'Add audio'}).click();
  await dialog(page).getByRole('radio', {name: 'Sena'}).click();
  await dialog(page).getByRole('button', {name: 'Turn on audio'}).click();

  await expect(page.getByText('Audio is on for Sena')).toBeVisible();
  await expect(dialog(page)).toHaveCount(0);
  await expect(word.getByRole('textbox').first()).toHaveValue('typed before');
  // the button of the new row, which opens the recorder
  await expect(word.getByRole('button', {name: 'Add audio'})).toHaveCount(1);
  await expect(word.getByRole('button', {name: 'Add audio'})).toBeFocused();
  expect(await vernacularIds(page)).toEqual([...before, 'seh-Zxxx-x-audio']);
  await word.getByRole('button', {name: 'Add audio'}).click();
  await expect(page.getByRole('button', {name: 'Select file'})).toBeVisible();
});

test('a row that a teammate turned on appears without reopening, and unsaved text stays', async ({page}) => {
  const word = await openWord(page, {role: UserProjectRole.Editor});
  await word.getByRole('textbox').first().fill('typed before');
  await expect(word.getByRole('button', {name: 'Add audio'})).toHaveCount(0);

  await page.evaluate(() => window.__PLAYWRIGHT_UTILS__.receiveAudio('seh-Zxxx-x-audio'));

  await expect(word.getByRole('button', {name: 'Add audio'})).toHaveCount(1);
  await expect(word.getByRole('textbox').first()).toHaveValue('typed before');
});

test('Not now changes nothing', async ({page}) => {
  const word = await openWord(page);
  const before = await vernacularIds(page);

  await word.getByRole('button', {name: 'Add audio'}).click();
  await dialog(page).getByRole('button', {name: 'Not now'}).click();

  await expect(dialog(page)).toHaveCount(0);
  await expect(word.getByRole('button', {name: 'Add audio'})).toBeFocused();
  expect(await vernacularIds(page)).toEqual(before);
});

test('an editor is told who to ask', async ({page}) => {
  const word = await openWord(page, {role: UserProjectRole.Editor});
  await expect(word.getByRole('button', {name: 'Add audio'})).toHaveCount(0);
  await openViewOptions(page);
  await expect(page.getByText('Ask a project manager to turn it on.')).toBeVisible();
  await expect(page.getByRole('button', {name: 'Turn on audio'})).toHaveCount(0);
});

test('a project with audio only offers its other languages, in the view options', async ({page}) => {
  const word = await openWord(page, {removeAudio: false});
  await expect(word.getByRole('button', {name: 'Add audio'})).toHaveCount(1); // the recorder
  await openViewOptions(page);
  await page.getByRole('button', {name: 'Add audio for another language'}).click();
  const another = page.getByRole('dialog', {name: 'Add audio for another language?'});
  await expect(another).toContainText('Language: Chichewa');
  await another.getByRole('button', {name: 'Add audio'}).click();

  await expect(page.getByText('Audio is on for Chichewa')).toBeVisible();
  await expect(word.getByRole('button', {name: 'Add audio'})).toHaveCount(2);
  await openViewOptions(page);
  await expect(page.getByRole('radio', {name: 'FieldWorks Lite'})).toBeVisible();
  await expect(page.getByRole('button', {name: 'Add audio for another language'})).toHaveCount(0);
});

test('a view with its own languages says that it hides the new row', async ({page}) => {
  const word = await openWord(page);
  await page.evaluate((base) => window.__PLAYWRIGHT_UTILS__.addCustomView({
    id: 'only-sena',
    name: 'Only Sena',
    base,
    entryFields: [{fieldId: 'lexemeForm'}],
    senseFields: [],
    exampleFields: [],
    vernacular: [{wsId: 'seh'}],
  }), ViewBase.FwLite);
  await openViewOptions(page);
  await page.getByRole('radio', {name: 'Only Sena'}).click();
  await expect(word.getByRole('button', {name: 'Add audio'})).toHaveCount(0);
  await page.getByRole('button', {name: 'Turn on audio'}).click();
  await dialog(page).getByRole('button', {name: 'Turn on audio'}).click();
  await expect(page.getByText("The view Only Sena doesn't show it.")).toBeVisible();
});

test.describe('on a phone without a microphone', () => {
  test.use({hasTouch: true, viewport: {width: 390, height: 844}});

  test('says that sound files can be chosen', async ({page}) => {
    await page.addInitScript(() => Object.defineProperty(navigator, 'mediaDevices', {value: undefined}));
    const word = await openWord(page);
    await word.getByRole('button', {name: 'Add audio'}).tap();
    await expect(dialog(page)).toContainText("This device can't record, but you can choose sound files.");
    await dialog(page).getByRole('button', {name: 'Turn on audio'}).tap();
    await expect(page.getByText('Audio is on for Sena')).toBeVisible();
    await expect(dialog(page)).toHaveCount(0);
    await expect(word.getByRole('button', {name: 'Add audio'})).toBeFocused();
  });
});
