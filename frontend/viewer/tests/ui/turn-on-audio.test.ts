import {expect, test, type Locator, type Page} from '@playwright/test';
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

/** The quiet microphone in a project without audio */
const microphone = (word: Locator, name = 'Turn on audio') => word.getByRole('button', {name, exact: true});
const recorder = (word: Locator) => word.getByRole('button', {name: /^Add audio/});

async function openViewOptions(page: Page) {
  await page.getByRole('button').filter({has: page.locator('.i-mdi-layers')}).last().click();
}

test('a manager turns on audio from a word, and unsaved text stays', async ({page}) => {
  const word = await openWord(page);
  const before = await vernacularIds(page);
  await word.getByRole('textbox').first().fill('typed before');
  const place = (await microphone(word).boundingBox())!;

  await microphone(word).click();
  await dialog(page).getByRole('radio', {name: 'Sena'}).click();
  await dialog(page).getByRole('button', {name: 'Turn on audio'}).click();

  await expect(page.getByText('Audio is on for Sena')).toBeVisible();
  await expect(dialog(page)).toHaveCount(0);
  await expect(word.getByRole('textbox').first()).toHaveValue('typed before');
  await expect(microphone(word)).toHaveCount(0);
  await expect(recorder(word)).toHaveCount(1);
  await expect(recorder(word)).toBeFocused();
  // the recorder is where the microphone was, right behind its text
  expect(await recorder(word).boundingBox()).toEqual(place);
  expect(await vernacularIds(page)).toEqual(before.toSpliced(before.indexOf('seh') + 1, 0, 'seh-Zxxx-x-audio'));
  await recorder(word).click();
  await expect(page.getByRole('button', {name: 'Select file'})).toBeVisible();
});

test('the microphone disappears when a teammate turns on audio, and unsaved text stays', async ({page}) => {
  const word = await openWord(page, {role: UserProjectRole.Editor});
  await word.getByRole('textbox').first().fill('typed before');
  await expect(microphone(word, 'Ask for audio')).toHaveCount(1);
  await expect(recorder(word)).toHaveCount(0);

  await page.evaluate(() => window.__PLAYWRIGHT_UTILS__.receiveAudio('seh-Zxxx-x-audio'));

  await expect(recorder(word)).toHaveCount(1);
  await expect(microphone(word, 'Ask for audio')).toHaveCount(0);
  await expect(word.getByRole('textbox').first()).toHaveValue('typed before');
});

test('Not now changes nothing', async ({page}) => {
  const word = await openWord(page);
  const before = await vernacularIds(page);

  await microphone(word).click();
  await dialog(page).getByRole('button', {name: 'Not now'}).click();

  await expect(dialog(page)).toHaveCount(0);
  await expect(microphone(word)).toBeFocused();
  expect(await vernacularIds(page)).toEqual(before);
});

test('it can be hidden for good, and brought back with Undo', async ({page}) => {
  const word = await openWord(page);
  const hide = async () => {
    await microphone(word).click();
    await dialog(page).getByRole('button', {name: "Don't show this again"}).click();
    await expect(dialog(page)).toHaveCount(0);
    await expect(microphone(word)).toHaveCount(0);
  };
  await hide();
  await expect(word.getByRole('textbox').first()).toBeFocused();
  await page.getByRole('button', {name: 'Undo'}).click();
  await expect(microphone(word)).toBeVisible();

  await hide();
  await openWord(page); // loads the app again
  await openViewOptions(page);
  await expect(page.getByRole('button', {name: 'Turn on audio'})).toHaveCount(1); // only the one in the view options
  await page.getByRole('button', {name: 'Turn on audio'}).click();
  await expect(dialog(page).getByRole('button', {name: 'Not now'})).toBeVisible();
  await expect(dialog(page).getByRole('button', {name: "Don't show this again"})).toHaveCount(0);
});

test('an editor learns who can turn it on, and what to tell them', async ({page}) => {
  // WebKit doesn't let tests read the clipboard
  await page.addInitScript(() => {
    Object.defineProperty(navigator, 'clipboard', {
      value: {writeText: (text: string) => Promise.resolve(void (document.body.dataset.copied = text))},
    });
  });
  const word = await openWord(page, {role: UserProjectRole.Editor});
  await microphone(word, 'Ask for audio').click();
  const ask = page.getByRole('dialog', {name: "Audio isn't on for this project"});
  await expect(ask).toContainText('A project manager can turn it on for everyone.');
  await expect(ask.getByRole('button', {name: 'Turn on audio'})).toHaveCount(0);
  await ask.getByRole('button', {name: 'Copy message'}).click();
  await expect(page.locator('body')).toHaveAttribute('data-copied', /choose “Turn on audio” in the view options/);
  await ask.getByRole('button', {name: "Don't show this again"}).click();
  await expect(microphone(word, 'Ask for audio')).toHaveCount(0);

  await openViewOptions(page);
  await expect(page.getByText('Ask a project manager to turn it on.')).toBeVisible();
  await expect(page.getByRole('button', {name: 'Turn on audio'})).toHaveCount(0);
});

test('there is one quiet microphone, on the word itself', async ({page}) => {
  await openWord(page);
  await expect(page.locator('main, body').first().getByRole('button', {name: 'Turn on audio', exact: true})).toHaveCount(1);
});

for (const width of [320, 1280]) {
  test(`long text stops before the microphone at ${width} pixels`, async ({page}) => {
    await page.setViewportSize({width, height: 800});
    const word = await openWord(page);
    const input = word.getByRole('textbox').first();
    await input.fill('a long text that goes on '.repeat(10));
    const place = (await microphone(word).boundingBox())!;
    const field = (await input.boundingBox())!;
    const padding = await input.evaluate((element) => parseFloat(getComputedStyle(element).paddingRight));
    expect(place.x).toBeGreaterThanOrEqual(field.x + field.width - padding);
    expect(place.x + place.width).toBeLessThanOrEqual(field.x + field.width);
    expect(place.y).toBeGreaterThanOrEqual(field.y);
    expect(place.y + place.height).toBeLessThanOrEqual(field.y + field.height);
  });
}

test('nobody is asked in a read-only project, or while adding a word', async ({page}) => {
  const word = await openWord(page);
  await expect(microphone(word)).toHaveCount(1);
  await page.evaluate(() => window.__PLAYWRIGHT_UTILS__.setWrite(false));
  await expect(microphone(word)).toHaveCount(0);
  await expect(microphone(word, 'Ask for audio')).toHaveCount(0);

  await page.evaluate(() => window.__PLAYWRIGHT_UTILS__.setWrite(true));
  await expect(microphone(word)).toHaveCount(1);
  await page.getByRole('button', {name: 'New Word'}).first().click();
  const newWord = page.getByRole('dialog');
  await expect(newWord.getByRole('textbox').first()).toBeVisible();
  await expect(newWord.getByRole('button', {name: 'Turn on audio'})).toHaveCount(0);
});

test('a project with audio only offers its other texts, in the view options', async ({page}) => {
  const word = await openWord(page, {removeAudio: false});
  await expect(microphone(word)).toHaveCount(0);
  await expect(recorder(word)).toHaveCount(1);
  await openViewOptions(page);
  await page.getByRole('button', {name: 'Add audio for another text'}).click();
  const another = page.getByRole('dialog', {name: 'Add audio for another text?'});
  await expect(another).toContainText('Language: Chichewa');
  await another.getByRole('button', {name: 'Add audio'}).click();

  await expect(page.getByText('Audio is on for Chichewa')).toBeVisible();
  await expect(recorder(word)).toHaveCount(2);
  await openViewOptions(page);
  await expect(page.getByRole('radio', {name: 'FieldWorks Lite'})).toBeVisible();
  await expect(page.getByRole('button', {name: 'Add audio for another text'})).toHaveCount(0);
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
  await expect(microphone(word)).toHaveCount(0);
  await page.getByRole('button', {name: 'Turn on audio'}).click();
  await dialog(page).getByRole('button', {name: 'Turn on audio'}).click();
  await expect(page.getByText("The view Only Sena doesn't show it.")).toBeVisible();
});

test.describe('on a phone without a microphone', () => {
  test.use({hasTouch: true, viewport: {width: 390, height: 844}});

  test('says that sound files can be chosen, and hiding does not open the keyboard', async ({page}) => {
    await page.addInitScript(() => Object.defineProperty(navigator, 'mediaDevices', {value: undefined}));
    const word = await openWord(page);
    await microphone(word).tap();
    await dialog(page).getByRole('button', {name: "Don't show this again"}).tap();
    await expect(microphone(word)).toHaveCount(0);
    await expect(word.getByRole('textbox').first()).not.toBeFocused();
    await page.getByRole('button', {name: 'Undo'}).tap();
    await microphone(word).tap();
    await expect(dialog(page)).toContainText("This device can't record, but you can choose sound files.");
    await dialog(page).getByRole('button', {name: 'Turn on audio'}).tap();
    await expect(page.getByText('Audio is on for Sena')).toBeVisible();
    await expect(dialog(page)).toHaveCount(0);
    await expect(recorder(word)).toBeFocused();
  });
});
