import {expect, test, type Page} from '@playwright/test';

import {DemoProjectPage} from './demo-project.page';

test.describe('Audio that is not saved yet', () => {
  const audioDialog = (page: Page) => page.getByRole('dialog').filter({has: page.locator('input[type="file"]').or(page.getByRole('button', {name: 'Save audio'}))});
  const question = (page: Page) => page.getByRole('alertdialog', {name: 'Discard this audio?'});
  const saveButton = (page: Page) => audioDialog(page).getByRole('button', {name: 'Save audio'});

  const waysOut: Record<string, (page: Page) => Promise<unknown>> = {
    'pressing Escape': (page) => page.keyboard.press('Escape'),
    'a click outside': (page) => page.mouse.click(5, 5),
    'going back': (page) => page.evaluate(() => history.back()),
    'the X': (page) => audioDialog(page).getByRole('button', {name: 'Close'}).click(),
  };

  test.beforeEach(async ({page}) => {
    // A microphone that needs no permission
    await page.addInitScript(() => {
      navigator.mediaDevices.getUserMedia = () => {
        const context = new AudioContext();
        const tone = context.createOscillator();
        const destination = context.createMediaStreamDestination();
        tone.connect(destination);
        tone.start();
        return Promise.resolve(destination.stream);
      };
    });
    const projectPage = new DemoProjectPage(page);
    await projectPage.goto();
    await projectPage.entriesList.selectFirstFullyVisibleEntry();
    await projectPage.entryView.waitForEntryLoaded();
    await page.getByRole('button', {name: 'Add audio'}).first().click();
    await expect(audioDialog(page)).toBeVisible();
  });

  async function chooseFile(page: Page) {
    const silence = Buffer.alloc(8044);
    silence.write('RIFF', 0); silence.writeUInt32LE(8036, 4); silence.write('WAVEfmt ', 8); silence.writeUInt32LE(16, 16);
    silence.writeUInt16LE(1, 20); silence.writeUInt16LE(1, 22); silence.writeUInt32LE(8000, 24); silence.writeUInt32LE(8000, 28);
    silence.writeUInt16LE(1, 32); silence.writeUInt16LE(8, 34); silence.write('data', 36); silence.writeUInt32LE(8000, 40);
    silence.fill(128, 44);
    await page.locator('input[type="file"][accept*="audio"]').setInputFiles({name: 'word.wav', mimeType: 'audio/wav', buffer: silence});
    await expect(saveButton(page)).toBeVisible();
  }

  for (const [name, leave] of Object.entries(waysOut)) {
    test(`${name} asks first, every time`, async ({page}) => {
      await chooseFile(page);
      const url = page.url();

      // Twice: whoever stays must be asked again, and Back must not leave the word
      for (let i = 0; i < 2; i++) {
        await leave(page);
        await expect(question(page)).toBeVisible();
        await question(page).getByRole('button', {name: `Don't discard`}).click();
        await expect(question(page)).toBeHidden();
        await expect(saveButton(page)).toBeVisible();
        expect(page.url()).toBe(url);
      }

      await leave(page);
      await question(page).getByRole('button', {name: 'Discard', exact: true}).click();
      await expect(question(page)).toBeHidden();
      await expect(audioDialog(page)).toBeHidden();
      expect(page.url()).toBe(url);
    });
  }

  test('going back from the question returns to the audio', async ({page}) => {
    await chooseFile(page);
    await page.evaluate(() => history.back());
    await expect(question(page)).toBeVisible();

    await page.evaluate(() => history.back());

    await expect(question(page)).toBeHidden();
    await expect(saveButton(page)).toBeVisible();
  });

  test('discarding audio of a new word keeps the word open', async ({page}) => {
    await audioDialog(page).getByRole('button', {name: 'Close'}).click();
    await page.getByRole('button', {name: 'New Word'}).click();
    const newWord = page.getByRole('dialog', {name: 'New Word'});
    await newWord.getByRole('button', {name: 'Add audio'}).first().click();
    await chooseFile(page);

    await page.evaluate(() => history.back());
    await question(page).getByRole('button', {name: 'Discard', exact: true}).click();

    await expect(saveButton(page)).toBeHidden();
    await expect(newWord).toBeVisible();
    await page.evaluate(() => history.back());
    await expect(newWord).toBeHidden();
  });

  test('Cancel and an empty dialog close without a question', async ({page}) => {
    await page.keyboard.press('Escape');
    await expect(audioDialog(page)).toBeHidden();
    await expect(question(page)).toBeHidden();

    await page.getByRole('button', {name: 'Add audio'}).first().click();
    await chooseFile(page);
    await audioDialog(page).getByRole('button', {name: 'Cancel'}).click();
    await expect(audioDialog(page)).toBeHidden();
    await expect(question(page)).toBeHidden();
  });

  test('a running recording is not lost either, and its button has a name', async ({page, browserName}) => {
    test.skip(browserName !== 'chromium', 'WebKit on Linux has no recorder');
    await page.getByRole('button', {name: 'Start recording'}).click();
    await expect(page.getByRole('button', {name: 'Stop recording'})).toBeVisible();

    await page.keyboard.press('Escape');
    await question(page).getByRole('button', {name: `Don't discard`}).click();
    await page.getByRole('button', {name: 'Stop recording'}).click();

    await expect(saveButton(page)).toBeVisible();
  });
});
