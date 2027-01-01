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
        const page = window as unknown as {microphones?: MediaStreamTrack[]; microphoneReady?: Promise<void>};
        (page.microphones ??= []).push(...destination.stream.getTracks());
        if (page.microphoneReady) return page.microphoneReady.then(() => destination.stream);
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
    });

    // On its own, because opening and closing this many dialogs takes WebKit on CI close to the time limit
    test(`${name} and Discard closes the dialog and stays on the word`, async ({page}) => {
      await chooseFile(page);
      const url = page.url();

      await leave(page);
      await question(page).getByRole('button', {name: 'Discard', exact: true}).click();
      await expect(question(page)).toBeHidden();
      await expect(audioDialog(page)).toBeHidden();
      expect(page.url()).toBe(url);
    });
  }

  test('Discard also works after choosing to stay', async ({page}) => {
    await chooseFile(page);
    const url = page.url();
    await waysOut['going back'](page);
    await question(page).getByRole('button', {name: `Don't discard`}).click();
    await expect(question(page)).toBeHidden();

    await waysOut['going back'](page);
    await question(page).getByRole('button', {name: 'Discard', exact: true}).click();

    await expect(audioDialog(page)).toBeHidden();
    expect(page.url()).toBe(url);
  });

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
    await page.getByRole('button', {name: 'New word'}).click();
    const newWord = page.getByRole('dialog', {name: 'New word'});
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

  test('the audio can be replaced without closing, and its length has a unit', async ({page, browserName}) => {
    await chooseFile(page);
    await expect(audioDialog(page).getByText('1.0 sec', {exact: true})).toBeVisible();
    await expect(audioDialog(page).getByRole('button', {name: 'Discard'})).toHaveCount(0);
    await audioDialog(page).getByRole('button', {name: 'Select another file'}).click();
    await expect(saveButton(page)).toBeHidden();

    test.skip(browserName !== 'chromium', 'WebKit on Linux has no recorder');
    await page.getByRole('button', {name: 'Start recording'}).click();
    await page.getByRole('button', {name: 'Stop recording'}).click();
    await expect(audioDialog(page).getByText(/^\d+\.\d sec$/)).toBeVisible();
    await audioDialog(page).getByRole('button', {name: 'Record again'}).click();
    await expect(page.getByRole('button', {name: 'Start recording'})).toBeVisible();
  });

  const liveMicrophones = (page: Page) => page.evaluate(() =>
    (window as unknown as {microphones: MediaStreamTrack[]}).microphones.filter(track => track.readyState === 'live').length);

  test('a discarded running recording does not come back', async ({page, browserName}) => {
    test.skip(browserName !== 'chromium', 'WebKit on Linux has no recorder');
    await page.getByRole('button', {name: 'Start recording'}).click();
    await expect(page.getByRole('button', {name: 'Stop recording'})).toBeVisible();
    await page.keyboard.press('Escape');
    await question(page).getByRole('button', {name: 'Discard', exact: true}).click();
    await expect(audioDialog(page)).toBeHidden();
    await expect.poll(() => liveMicrophones(page)).toBe(0);
    await expect(page.locator('[data-sonner-toast]')).toBeHidden(); // no error

    await page.getByRole('button', {name: 'Add audio'}).first().click();

    await expect(page.getByRole('button', {name: 'Start recording'})).toBeVisible();
    await expect(saveButton(page)).toBeHidden();
  });

  test('closing while the microphone starts leaves it off', async ({page, browserName}) => {
    test.skip(browserName !== 'chromium', 'WebKit on Linux has no recorder');
    await page.evaluate(() => {
      const state = window as unknown as {microphoneReady?: Promise<void>; startMicrophone: () => void};
      state.microphoneReady = new Promise(resolve => state.startMicrophone = resolve);
    });
    await page.getByRole('button', {name: 'Start recording'}).click();
    await page.keyboard.press('Escape');
    await expect(page.getByRole('dialog')).toHaveCount(0);

    await page.evaluate(() => (window as unknown as {startMicrophone: () => void}).startMicrophone());

    await expect.poll(() => liveMicrophones(page)).toBe(0);
    await page.getByRole('button', {name: 'Add audio'}).first().click();
    await expect(page.getByRole('button', {name: 'Start recording'})).toBeVisible();
    await page.keyboard.press('Escape');
    await expect(audioDialog(page)).toBeHidden();
  });

  test('stays open while saving, and keeps the audio if that fails', async ({page}) => {
    await chooseFile(page);
    await page.evaluate(() => {
      const api = window.__PLAYWRIGHT_UTILS__.demoApi;
      const save = api.saveFile.bind(api);
      api.saveFile = async () => {
        api.saveFile = save;
        await new Promise<void>(resolve => (window as unknown as {failSave: () => void}).failSave = resolve);
        throw new Error('no space left');
      };
    });
    const url = page.url();
    await saveButton(page).click();
    await expect(audioDialog(page).getByRole('button', {name: 'Cancel'})).toBeDisabled();
    await expect(audioDialog(page).getByRole('button', {name: 'Select another file'})).toBeDisabled();

    for (const leave of [waysOut['pressing Escape'], waysOut['a click outside'], waysOut['going back'], waysOut['going back']]) {
      await leave(page);
      await page.waitForTimeout(300);
      await expect(saveButton(page)).toBeVisible();
      await expect(question(page)).toBeHidden();
      expect(page.url()).toBe(url);
    }

    await page.evaluate(() => (window as unknown as {failSave: () => void}).failSave());
    await expect(audioDialog(page).getByRole('button', {name: 'Cancel'})).toBeEnabled();
    await saveButton(page).press('Enter'); // the error message covers it
    await expect(audioDialog(page)).toBeHidden();
    expect(page.url()).toBe(url);
  });

  test('is still there when the app stops while saving it', async ({page}) => {
    await chooseFile(page);
    await page.evaluate(() => (window.__PLAYWRIGHT_UTILS__.demoApi.saveFile = () => new Promise(() => {})));
    await saveButton(page).click();
    await page.reload();
    const message = page.getByText(/^Audio was not saved: .+, .+/);
    await expect(message).toBeVisible();
    const download = page.waitForEvent('download');
    await page.getByRole('button', {name: 'Download'}).click();
    expect((await download).suggestedFilename()).toBe('word.wav');

    await page.getByRole('button', {name: 'Add audio'}).nth(1).click();
    await expect(audioDialog(page)).toBeVisible();
    await expect(saveButton(page)).toBeHidden(); // it is for another field
    await audioDialog(page).getByRole('button', {name: 'Close'}).click();
    await page.getByRole('button', {name: 'Add audio'}).first().click();
    await expect(message).toBeHidden();
    await expect(saveButton(page)).toBeEnabled();
    await saveButton(page).press('Enter');
    await expect(audioDialog(page)).toBeHidden();
    await page.reload();
    await expect(page.getByRole('button', {name: 'Add audio'}).first()).toBeVisible();
    await page.waitForTimeout(500);
    await expect(message).toBeHidden();
  });

  test('that is discarded does not come back', async ({page}) => {
    await chooseFile(page);
    await waysOut['the X'](page);
    await question(page).getByRole('button', {name: 'Discard', exact: true}).click();
    await expect(audioDialog(page)).toBeHidden();
    await page.reload();
    await expect(page.getByRole('button', {name: 'Add audio'}).first()).toBeVisible();
    await page.waitForTimeout(500);
    await expect(page.getByText('Audio was not saved')).toBeHidden();
    await page.getByRole('button', {name: 'Add audio'}).first().click();
    await expect(audioDialog(page)).toBeVisible();
    await expect(saveButton(page)).toBeHidden();
  });

  test('can be saved again after the connection was lost', async ({page}) => {
    await chooseFile(page);
    await page.evaluate(() => {
      const api = window.__PLAYWRIGHT_UTILS__.demoApi;
      const save = api.saveFile.bind(api);
      api.saveFile = () => {
        api.saveFile = save;
        return new Promise(() => {});
      };
    });
    await saveButton(page).click();
    await page.evaluate(() => {
      window.dispatchEvent(new Event('fwlite-connection-lost'));
      window.dispatchEvent(new Event('fwlite-connection-restored'));
    });
    await expect(saveButton(page)).toBeEnabled();
    await expect(page.getByText('The audio may not have been saved. Try again when the connection is back.')).toBeVisible();
    await expect(page.getByText('Error', {exact: true})).toHaveCount(0);
    await saveButton(page).press('Enter');
    await expect(audioDialog(page)).toBeHidden();
  });

  test('says what to do when the microphone is refused, and a file can still be chosen', async ({page, browserName}) => {
    test.skip(browserName !== 'chromium', 'WebKit on Linux has no recorder');
    await page.keyboard.press('Escape');
    await expect(audioDialog(page)).toBeHidden();
    await page.evaluate(() => navigator.mediaDevices.getUserMedia = () => Promise.reject(new DOMException('Permission denied', 'NotAllowedError')));
    await page.getByRole('button', {name: 'Add audio'}).first().click();
    const problem = audioDialog(page).getByRole('alert');
    await expect(problem).toHaveText("FieldWorks Lite can't use the microphone. Allow it in the settings of your device or browser.");
    await audioDialog(page).locator('[data-recorder-trigger], button:has(.i-mdi-microphone)').first().click();
    await expect(problem).toBeVisible();
    await expect(page.getByText('NotAllowedError')).toHaveCount(0);
    await chooseFile(page);
  });

  test('a file that is no audio is refused with a reason', async ({page}) => {
    await page.locator('input[type="file"][accept*="audio"]').setInputFiles({name: 'notes.txt', mimeType: 'text/plain', buffer: Buffer.from('notes')});
    await expect(page.getByText("This file can't be used as audio. Select another one.")).toBeVisible();
    await expect(saveButton(page)).toBeHidden();
    await chooseFile(page);
  });
});
