import {expect, test, type Locator, type Page} from '@playwright/test';
import {MorphTypeKind} from '$lib/dotnet-types/generated-types/MiniLcm/Models/MorphTypeKind';
import {SortField} from '$lib/dotnet-types/generated-types/MiniLcm/SortField';
import {ViewBase} from '$lib/dotnet-types/generated-types/MiniLcm/Models/ViewBase';
import type {ICustomView} from '$lib/dotnet-types/generated-types/MiniLcm/Models/ICustomView';

import {DemoProjectPage} from './demo-project.page';

const seh = {wsId: 'seh', abbreviation: 'Sen'};
const latin = {wsId: 'seh-Latn', abbreviation: 'Lat'};
const arabic = {wsId: 'seh-Arab', abbreviation: 'Ara'};
const ipa = {wsId: 'seh-fonipa', abbreviation: 'Ipa'};
const recording = {wsId: 'seh-Zxxx-x-audio', abbreviation: 'Rec'};
const recording2 = {wsId: 'seh-Zxxx-x-audio-two', abbreviation: 'Rec2'};
const written2 = {wsId: 'seh-x-two', abbreviation: 'Two'};
const english = {wsId: 'en', abbreviation: 'Eng'};
const englishRecording = {wsId: 'en-Zxxx-x-audio', abbreviation: 'EnR'};

type Ws = {wsId: string; abbreviation: string};
const oldRecording = 'sil-media://staging.languagedepot.org/99cfbab9-74c7-478c-bf68-636e62c6b72f';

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
});

/** Opens a word in a demo project with these writing systems */
async function openWord(page: Page, vernacular: Ws[], word: {lexemeForm?: Record<string, string>; sentence?: Record<string, string>} = {}) {
  const analysis = [english, englishRecording];
  await page.route('**/project/demo/demo-entry-data.ts*', async (route) => {
    const response = await route.fetch();
    await route.fulfill({
      response,
      body: `${await response.text()}
        for (const [type, all] of Object.entries(${JSON.stringify({vernacular, analysis})})) {
          const [example] = writingSystems[type];
          writingSystems[type].splice(0, Infinity, ...all.map(ws => ({
            ...example, ...ws, id: ws.wsId, name: ws.abbreviation, isAudio: ws.wsId.includes('audio'),
          })));
        }`,
    });
  });
  await new DemoProjectPage(page).goto();
  const id = await page.evaluate(
    async ({lexemeForm, sentence, morphType, order}) => {
      const rich = Object.fromEntries(Object.entries(sentence).map(([ws, text]) => [ws, {spans: [{text, ws}]}]));
      const id = crypto.randomUUID();
      const senseId = crypto.randomUUID();
      const api = window.__PLAYWRIGHT_UTILS__.demoApi;
      // Based on another entry, which has every field
      const example = (await api.getEntries({offset: 0, count: 50, order})).find(e => !e.components.length && !e.complexForms.length)!;
      await api.createEntry(
        {
          ...example,
          id,
          lexemeForm,
          citationForm: {},
          note: {},
          literalMeaning: {},
          morphType,
          senses: [
            {
              id: senseId,
              entryId: id,
              gloss: {en: 'gloss'},
              definition: {},
              semanticDomains: [],
              pictures: [],
              exampleSentences: [{id: crypto.randomUUID(), senseId, sentence: rich, translations: []}],
            },
          ],
        },
        {includeComplexFormsAndComponents: true, autoAddMainPublication: false},
      );
      return id;
    },
    {lexemeForm: {}, sentence: {}, ...word, morphType: MorphTypeKind.Stem, order: {field: SortField.Headword, writingSystem: 'default', ascending: true}},
  );
  // In the app, so the demo keeps the word
  await page.evaluate((id) => {
    history.pushState({}, '', `/testing/project-view/browse?entryId=${id}&entryOpen=true`);
    window.dispatchEvent(new PopStateEvent('popstate'));
  }, id);
  await expect(field(page, 'lexemeForm')).toBeVisible();
  return id;
}

const field = (page: Page, fieldId: string) => page.locator(`[data-field-id="${fieldId}"]:visible`).first();
const button = (within: Page | Locator, name: string) => within.getByRole('button', {name, exact: true});

/** The buttons are at the end of this text */
async function expectButtonsIn(within: Locator, label: string) {
  const text = (await within.getByRole('textbox', {name: label}).boundingBox())!;
  const buttons = (await within.locator('[data-audio-buttons]').boundingBox())!;
  expect(buttons.y).toBeGreaterThanOrEqual(text.y);
  expect(buttons.y + buttons.height).toBeLessThanOrEqual(text.y + text.height);
  expect(buttons.x + buttons.width).toBeLessThanOrEqual(text.x + text.width);
}

/** Chooses a view with only the word, in these vernacular writing systems */
async function openView(page: Page, shown?: Ws[]) {
  const view = await page.evaluate(
    ({base, vernacular}) => window.__PLAYWRIGHT_UTILS__.addCustomView({
      id: crypto.randomUUID(), name: 'Changing', base, vernacular,
      entryFields: [{fieldId: 'lexemeForm'}], senseFields: [], exampleFields: [], isDefault: false,
    } as unknown as ICustomView),
    {base: ViewBase.FwLite, vernacular: shown?.map(({wsId}) => ({wsId}))},
  );
  await page.getByRole('button', {name: 'View options'}).last().click();
  await page.getByRole('radio', {name: /Changing/}).click();
  await page.keyboard.press('Escape');
  return view;
}

const showInView = (page: Page, view: ICustomView, shown: Ws[]) => page.evaluate(
  (view) => window.__PLAYWRIGHT_UTILS__.updateCustomView(view),
  {...view, vernacular: shown.map(({wsId}) => ({wsId}))} as ICustomView,
);

function savedEntry(page: Page, id: string) {
  return page.evaluate(async (id) => {
    const entry = (await window.__PLAYWRIGHT_UTILS__.demoApi.getEntry(id))!;
    return {lexemeForm: entry.lexemeForm, sense: entry.senses[0], sentence: entry.senses[0].exampleSentences[0].sentence};
  }, id);
}

async function record(page: Page) {
  const dialog = page.getByRole('dialog');
  await dialog.locator('button:has(.i-mdi-microphone)').click();
  await expect(dialog.locator('.i-mdi-stop')).toBeVisible();
  await page.waitForTimeout(300);
  await dialog.locator('button:has(.i-mdi-stop)').click();
  // The first recording on a fresh dev server waits for the converter to load
  await expect(button(page, 'Save audio')).toBeEnabled({timeout: 15_000});
}

async function chooseFile(page: Page) {
  const silence = Buffer.alloc(8044, 128);
  silence.write('RIFF', 0); silence.writeUInt32LE(8036, 4); silence.write('WAVEfmt ', 8); silence.writeUInt32LE(16, 16);
  silence.writeUInt16LE(1, 20); silence.writeUInt16LE(1, 22); silence.writeUInt32LE(8000, 24); silence.writeUInt32LE(8000, 28);
  silence.writeUInt16LE(1, 32); silence.writeUInt16LE(8, 34); silence.write('data', 36); silence.writeUInt32LE(8000, 40);
  await page.locator('input[type="file"][accept*="audio"]').setInputFiles({name: 'word.wav', mimeType: 'audio/wav', buffer: silence});
  await expect(button(page, 'Save audio')).toBeEnabled({timeout: 15_000});
}

async function save(page: Page) {
  await button(page, 'Save audio').click();
  await expect(page.getByRole('dialog')).toBeHidden();
}

test.describe('recording', () => {
  test.skip(({browserName}) => browserName !== 'chromium', 'WebKit on Linux has no recorder');

  test('for one text goes to the audio writing system of that text', async ({page}) => {
    const id = await openWord(page, [ipa, recording, seh, written2, recording2], {lexemeForm: {seh: 'tone', 'seh-x-two': 'two'}});
    const word = field(page, 'lexemeForm');
    await expect(word.locator('label')).toHaveText(['Ipa', 'Sen', 'Two']);

    await button(word, 'Add audio (Word: Two)').click();
    await expect(page.getByRole('heading', {name: 'Word: Two'})).toBeVisible();
    await record(page);
    await save(page);
    await button(word, 'Add audio (Word: Sen)').click();
    await expect(page.getByRole('heading', {name: 'Word: Sen'})).toBeVisible();
    await record(page);
    await save(page);

    await expect(button(word, 'Play audio (Word: Sen)')).toBeFocused();
    const {lexemeForm} = await savedEntry(page, id);
    expect(Object.keys(lexemeForm).sort()).toEqual(['seh', 'seh-Zxxx-x-audio', 'seh-Zxxx-x-audio-two', 'seh-x-two']);
    expect(lexemeForm).toMatchObject({seh: 'tone', 'seh-x-two': 'two'});
    expect(lexemeForm['seh-Zxxx-x-audio']).toContain('demo-upload/');
    expect(lexemeForm['seh-Zxxx-x-audio-two']).toContain('demo-upload/');
    expect(lexemeForm['seh-Zxxx-x-audio']).not.toBe(lexemeForm['seh-Zxxx-x-audio-two']);
  });

  test('for several scripts sits in the first one, and says what it belongs to', async ({page}) => {
    const id = await openWord(page, [recording, latin, ipa, arabic], {lexemeForm: {'seh-Latn': 'tone'}});
    const word = field(page, 'lexemeForm');
    await expect(word.locator('label')).toHaveText(['Lat', 'Ipa', 'Ara']);
    await expect(word.locator('[data-audio-buttons]')).toHaveCount(1);
    await expectButtonsIn(word, 'Lat');

    await button(word, 'Add audio (Word: Lat, Ara)').click();
    await expect(page.getByRole('dialog').getByText('One recording for: Lat, Ara')).toBeVisible();
    await record(page);
    await save(page);

    await expect(button(word, 'Play audio (Word: Lat, Ara)')).toBeFocused();
    await expect(word.locator('[data-audio-buttons]')).toHaveCount(1);
    const {lexemeForm} = await savedEntry(page, id);
    expect(Object.keys(lexemeForm).sort()).toEqual(['seh-Latn', 'seh-Zxxx-x-audio']);

    await page.keyboard.press('Tab');
    await expect(button(word, 'Audio options (Word: Lat, Ara)')).toBeFocused();
    await page.keyboard.press('Enter');
    await expect(page.getByRole('menu').getByRole('group', {name: 'One recording for: Lat, Ara'})).toBeVisible();
  });

  test('for several scripts is kept when the text with the button is hidden meanwhile', async ({page}) => {
    const id = await openWord(page, [latin, recording, arabic]);
    const word = field(page, 'lexemeForm');
    const view = await openView(page, [latin, recording, arabic]);
    await button(word, 'Add audio (Word: Lat, Ara)').click();
    await record(page);

    await showInView(page, view, [recording, arabic]);
    await expect(page.locator('label', {hasText: /^Lat$/})).toHaveCount(0);
    await save(page);

    await expect(word.locator('label')).toHaveText(['Ara']);
    await expect(button(word, 'Play audio (Word: Ara)')).toBeVisible();
    expect(Object.keys((await savedEntry(page, id)).lexemeForm)).toEqual([recording.wsId]);
  });

  for (const [layout, vernacular, name] of [['in a field', [seh, recording], 'Sen'], ['in its own row', [written2, recording], 'Rec']] as const) {
    test(`again ${layout} replaces only that recording`, async ({page}) => {
      const id = await openWord(page, [...vernacular], {lexemeForm: {[recording.wsId]: oldRecording}, sentence: {[recording.wsId]: oldRecording}});
      const word = field(page, 'lexemeForm');
      const options = button(word, `Audio options (Word: ${name})`);
      if (layout === 'in a field') {
        await options.click();
        await page.getByRole('menuitem', {name: 'Show player'}).click();
      }
      await expect(word.getByRole('slider')).toBeVisible();
      await options.click();
      await page.getByRole('menuitem', {name: 'Replace audio'}).click();
      await record(page);
      await save(page);

      await expect(button(word, `Play audio (Word: ${name})`)).toBeFocused();
      await expect(word.getByRole('slider')).toBeVisible();
      const saved = await savedEntry(page, id);
      expect(saved.lexemeForm).toEqual({[recording.wsId]: expect.stringContaining('demo-upload/') as unknown});
      expect(saved.sentence[recording.wsId].spans[0].text).toBe(oldRecording);
    });
  }

  test('of a sentence is kept with the text that was typed before it', async ({page}) => {
    const id = await openWord(page, [seh, recording], {sentence: {seh: 'old'}});
    const sentence = field(page, 'sentence');
    await sentence.getByRole('textbox').click();
    await page.keyboard.press('End');
    await page.keyboard.type(' and new');

    await button(sentence, 'Add audio (Sentence: Sen)').click();
    await record(page);
    await save(page);

    const saved = (await savedEntry(page, id)).sentence;
    expect(saved['seh'].spans.map((s) => s.text).join('')).toBe('old and new');
    expect(saved['seh-Zxxx-x-audio'].spans).toEqual([{text: expect.stringContaining('demo-upload/') as unknown, ws: 'seh-Zxxx-x-audio'}]);
  });

  test('survives a view that moves or hides its control, and still goes where it was started', async ({page}) => {
    const id = await openWord(page, [seh, recording, written2, recording2]);
    const view = await openView(page);
    await button(field(page, 'lexemeForm'), 'Add audio (Word: Sen)').click();
    await record(page);

    for (const shown of [[recording], [written2, recording2]]) {
      await showInView(page, view, shown);
      await page.waitForTimeout(300);
      await expect(button(page, 'Save audio')).toBeEnabled();
    }
    await save(page);

    expect(Object.keys((await savedEntry(page, id)).lexemeForm)).toEqual(['seh-Zxxx-x-audio']);
  });
});

/** What a sync or another window can do to the field while someone records */
const changes: Record<string, (page: Page, id: string) => Promise<unknown>> = {
  'the word is deleted': (page, id) => page.evaluate((id) => window.__PLAYWRIGHT_UTILS__.demoApi.deleteEntry(id), id),
  'the meaning is deleted': (page, id) => page.evaluate(async (id) => {
    const api = window.__PLAYWRIGHT_UTILS__.demoApi;
    await api.deleteSense(id, (await api.getEntry(id))!.senses[0].id);
  }, id),
  // The dialog covers the list, so a real click can't reach it
  'another word opens': (page) => new DemoProjectPage(page).entriesList.entryRows.first().dispatchEvent('click'),
};
const setWrite = (page: Page, write: boolean) => page.evaluate((write) => window.__PLAYWRIGHT_UTILS__.setWrite(write), write);
const cannotSave = (page: Page) => page.getByRole('dialog').getByRole('alert').filter({hasText: 'Download it to keep it'});

/** From now on an upload waits for finishUpload() */
async function holdUploads(page: Page) {
  await page.evaluate(() => {
    const api = window.__PLAYWRIGHT_UTILS__.demoApi;
    const saveFile = api.saveFile.bind(api);
    api.saveFile = async (...args) => {
      await new Promise<void>((resolve) => ((window as unknown as {finishUpload: () => void}).finishUpload = resolve));
      return saveFile(...args);
    };
  });
}
const finishUpload = (page: Page) => page.evaluate(() => (window as unknown as {finishUpload: () => void}).finishUpload());

test.describe('while someone adds audio', () => {
  for (const [change, happen] of Object.entries(changes)) {
    test(`and ${change}, the audio can still be downloaded`, async ({page}) => {
      const errors: Error[] = [];
      page.on('pageerror', (error) => {
        // Harmless, global-errors.ts ignores it too
        if (!error.message.includes('ResizeObserver loop completed with undelivered notifications')) errors.push(error);
      });
      const id = await openWord(page, [seh, recording]);
      await button(field(page, 'definition'), 'Add audio (Definition: Eng)').click();
      await chooseFile(page);

      await happen(page, id);

      await expect(cannotSave(page)).toBeVisible();
      await expect(button(page, 'Save audio')).toBeDisabled();
      const download = page.waitForEvent('download');
      await button(page, 'Download').click();
      expect((await download).suggestedFilename()).toContain('word');
      await button(page, 'Cancel').click();
      await expect(page.getByRole('dialog')).toBeHidden();
      expect(errors).toEqual([]);
    });
  }

  test('and the field turns read-only, saving waits until it can be edited again', async ({page}) => {
    const id = await openWord(page, [seh, recording]);
    await button(field(page, 'lexemeForm'), 'Add audio (Word: Sen)').click();
    await chooseFile(page);

    await setWrite(page, false);
    await expect(cannotSave(page)).toBeVisible();
    await expect(button(page, 'Save audio')).toBeDisabled();
    await setWrite(page, true);
    await expect(cannotSave(page)).toBeHidden();
    await save(page);

    expect(Object.keys((await savedEntry(page, id)).lexemeForm)).toEqual([recording.wsId]);
  });

  test('and the field turns read-only during the upload, nothing is written and the audio stays', async ({page}) => {
    const id = await openWord(page, [seh, recording]);
    await button(field(page, 'lexemeForm'), 'Add audio (Word: Sen)').click();
    await chooseFile(page);
    await holdUploads(page);
    await button(page, 'Save audio').click();

    await setWrite(page, false);
    await expect(cannotSave(page)).toBeVisible();
    await finishUpload(page);

    await expect(page.locator('[data-sonner-toast]')).toBeVisible(); // the upload is done
    await expect(button(page, 'Download')).toBeVisible();
    expect((await savedEntry(page, id)).lexemeForm).toEqual({});
  });

  test('and the app stops during the upload, the audio is still there the next time', async ({page}) => {
    await openWord(page, [seh, recording]);
    // One that the demo has again after a reload
    const projectPage = new DemoProjectPage(page);
    const {headword} = await projectPage.api.getEntryAtIndex(10);
    await projectPage.selectEntryByFilter(headword);
    await button(field(page, 'definition'), 'Add audio (Definition: Eng)').click();
    await chooseFile(page);
    await page.evaluate(() => (window.__PLAYWRIGHT_UTILS__.demoApi.saveFile = () => new Promise(() => {})));
    await button(page, 'Save audio').click();
    await page.reload();

    const message = page.getByText(/^Audio was not saved: .+, .+/);
    await expect(message).toBeVisible();
    const download = page.waitForEvent('download');
    await button(page, 'Download').click();
    expect((await download).suggestedFilename()).toContain('word');

    // Taken up again on a device that is full by now, the app stops once more
    await page.evaluate(() => {
      IDBObjectStore.prototype.put = () => { throw new DOMException('full', 'QuotaExceededError'); };
    });
    await button(field(page, 'definition'), 'Add audio (Definition: Eng)').click();
    await expect(button(page, 'Save audio')).toBeEnabled();
    await page.waitForTimeout(500);
    await page.reload();
    await expect(message).toBeVisible();

    await button(field(page, 'definition'), 'Add audio (Definition: Eng)').click();
    await expect(message).toBeHidden();
    await expect(button(page, 'Save audio')).toBeEnabled();
    await button(page, 'Save audio').press('Enter');
    await expect(page.getByRole('dialog')).toBeHidden();
    await page.reload();
    await expect(field(page, 'definition')).toBeVisible();
    await page.waitForTimeout(500);
    await expect(message).toBeHidden();
  });

  test('and cancels during the upload, it goes nowhere, not even into the next field', async ({page}) => {
    const id = await openWord(page, [seh, recording]);
    await button(field(page, 'lexemeForm'), 'Add audio (Word: Sen)').click();
    await chooseFile(page);
    await holdUploads(page);
    await button(page, 'Save audio').click();
    const cancel = button(page, 'Cancel');
    test.skip(await cancel.isDisabled(), 'Saving cannot be cancelled');
    await cancel.click();
    await expect(page.getByRole('dialog')).toBeHidden();
    await button(field(page, 'definition'), 'Add audio (Definition: Eng)').click();
    await chooseFile(page);

    await finishUpload(page);

    await expect(page.locator('[data-sonner-toast]')).toBeVisible(); // the upload is done
    await expect(button(page, 'Save audio')).toBeEnabled();
    const {lexemeForm, sense} = await savedEntry(page, id);
    expect([lexemeForm, sense.definition]).toEqual([{}, {}]);
  });

  test('and discards it during the upload, the next one can be saved', async ({page}) => {
    const id = await openWord(page, [seh, recording]);
    await button(field(page, 'lexemeForm'), 'Add audio (Word: Sen)').click();
    await chooseFile(page);
    await holdUploads(page);
    await button(page, 'Save audio').click();
    const discard = button(page, 'Select another file');
    test.skip(await discard.isDisabled(), 'Saving cannot be discarded');
    await discard.click();
    await chooseFile(page);

    await finishUpload(page);

    await expect(page.locator('[data-sonner-toast]')).toBeVisible(); // the upload is done
    await expect(button(page, 'Save audio')).toBeEnabled();
    expect((await savedEntry(page, id)).lexemeForm).toEqual({});
  });

  test('and meanwhile the word changes elsewhere, both are kept', async ({page}) => {
    const id = await openWord(page, [seh, recording]);
    await button(field(page, 'definition'), 'Add audio (Definition: Eng)').click();
    await chooseFile(page);
    await page.evaluate(async (id) => {
      const api = window.__PLAYWRIGHT_UTILS__.demoApi;
      const before = (await api.getEntry(id))!;
      const entry = structuredClone(before);
      const [sense] = entry.senses;
      entry.lexemeForm = {seh: 'changed elsewhere'};
      entry.senses = [{...structuredClone(sense), id: crypto.randomUUID(), gloss: {en: 'new first'}, exampleSentences: []}, {...sense, gloss: {en: 'changed gloss'}}];
      await api.updateEntry(before, entry);
    }, id);
    await expect(page.getByText('changed elsewhere').first()).toBeAttached();
    await save(page);

    const {lexemeForm, senses} = await page.evaluate(async (id) => (await window.__PLAYWRIGHT_UTILS__.demoApi.getEntry(id))!, id);
    expect(lexemeForm).toEqual({seh: 'changed elsewhere'});
    expect(senses.map((s) => [s.gloss['en'], Object.keys(s.definition)])).toEqual([['new first', []], ['changed gloss', [englishRecording.wsId]]]);
  });

  test('a running recording goes on when the meaning is deleted', async ({page, browserName}) => {
    test.skip(browserName !== 'chromium', 'WebKit on Linux has no recorder');
    const id = await openWord(page, [seh, recording]);
    await button(field(page, 'definition'), 'Add audio (Definition: Eng)').click();
    await page.getByRole('dialog').locator('button:has(.i-mdi-microphone)').click();
    await expect(page.getByRole('dialog').locator('.i-mdi-stop')).toBeVisible();

    await changes['the meaning is deleted'](page, id);

    await expect(cannotSave(page)).toBeVisible();
    await page.getByRole('dialog').locator('button:has(.i-mdi-stop)').click();
    await expect(button(page, 'Download')).toBeVisible({timeout: 15_000});
  });
});

test('a view that hides the text gives the recording its own row', async ({page}) => {
  await openWord(page, [seh, recording], {lexemeForm: {seh: 'tone', [recording.wsId]: oldRecording}});
  await expect(field(page, 'lexemeForm').locator('label')).toHaveText(['Sen']);
  await openView(page, [recording]);

  await expect(field(page, 'lexemeForm').locator('label')).toHaveText(['Rec']);
  await expect(button(field(page, 'lexemeForm'), 'Play audio (Word: Rec)')).toBeVisible();
});

test('unclear recordings keep their rows', async ({page}) => {
  const twin = {wsId: 'seh-Zxxx-x-two-audio', abbreviation: 'Twin'};
  await openWord(page, [seh, recording2, written2, twin]);
  await expect(field(page, 'lexemeForm').locator('label')).toHaveText(['Sen', 'Rec2', 'Two', 'Twin']);
});

const removalQuestion = (page: Page) => page.getByRole('alertdialog', {name: 'Delete recording'});

async function askToRemove(page: Page, within: Locator, name: string) {
  await button(within, `Audio options (${name})`).click();
  await page.getByRole('menuitem', {name: 'Remove audio'}).click();
  await expect(removalQuestion(page)).toBeVisible();
}

test('removing a recording asks first, and leaves the text and the focus', async ({page}) => {
  const id = await openWord(page, [seh, recording], {lexemeForm: {seh: 'tone', [recording.wsId]: oldRecording}});
  const word = field(page, 'lexemeForm');
  await askToRemove(page, word, 'Word: Sen');
  await expect(removalQuestion(page)).toContainText('recording: Word (Sen)?');
  expect((await savedEntry(page, id)).lexemeForm).toEqual({seh: 'tone', [recording.wsId]: oldRecording});
  await button(page, 'Delete recording').click();

  await expect(button(word, 'Add audio (Word: Sen)')).toBeFocused();
  await expect.poll(async () => (await savedEntry(page, id)).lexemeForm).toEqual({seh: 'tone'});
});

test('a recording of a sentence is removed after the question too', async ({page}) => {
  const id = await openWord(page, [seh, recording], {sentence: {seh: 'a sentence', [recording.wsId]: oldRecording}});
  const sentence = field(page, 'sentence');
  await askToRemove(page, sentence, 'Sentence: Sen');
  await button(page, 'Delete recording').click();

  await expect(button(sentence, 'Add audio (Sentence: Sen)')).toBeFocused();
  await expect.poll(async () => Object.keys((await savedEntry(page, id)).sentence)).toEqual(['seh']);
});

for (const [how, answer] of [
  ["Don't delete", (page) => button(page, "Don't delete").click()],
  ['Escape', (page) => page.keyboard.press('Escape')],
  // A second press of the key that chose "Remove audio" deletes nothing
  ['Enter, then Escape', async (page) => {
    await page.keyboard.press('Enter');
    await page.keyboard.press('Escape');
  }],
  ['Back', (page) => page.goBack()],
] satisfies [string, (page: Page) => Promise<unknown>][]) {
  test(`a recording that was just added stays when the question is answered with ${how}`, async ({page}) => {
    const id = await openWord(page, [seh, recording]);
    const word = field(page, 'lexemeForm');
    await button(word, 'Add audio (Word: Sen)').click();
    await chooseFile(page);
    await save(page);
    const {lexemeForm} = await savedEntry(page, id);
    expect(Object.keys(lexemeForm)).toEqual([recording.wsId]);
    await askToRemove(page, word, 'Word: Sen');

    await answer(page);

    await expect(removalQuestion(page)).toBeHidden();
    await expect(button(word, 'Play audio (Word: Sen)')).toBeVisible();
    await page.waitForTimeout(500); // longer than an edit takes to be saved
    expect((await savedEntry(page, id)).lexemeForm).toEqual(lexemeForm);
  });
}

test.describe('while the question about removing a recording is open', () => {
  const notRemoved = (page: Page) => page.getByText('The recording was not removed, because its field has changed.');
  const newRecording = oldRecording.replace('99cfbab9', '11111111');
  const recordings = (page: Page, id: string) => page.evaluate(async (id) =>
    (await window.__PLAYWRIGHT_UTILS__.demoApi.getEntry(id).catch(() => undefined))?.senses.map((sense) => sense.definition), id);
  const inDefinition = (audioId: string) => ({[englishRecording.wsId]: {spans: [{text: audioId, ws: englishRecording.wsId}]}});

  async function openWithRecording(page: Page) {
    const id = await openWord(page, [seh, recording]);
    await change(page, id, oldRecording);
    await expect(button(field(page, 'definition'), 'Play audio (Definition: Eng)')).toBeVisible();
    await askToRemove(page, field(page, 'definition'), 'Definition: Eng');
    return id;
  }
  /** As a sync does */
  const change = (page: Page, id: string, audioId: string) => page.evaluate(async ({id, definition}) => {
    const api = window.__PLAYWRIGHT_UTILS__.demoApi;
    const before = (await api.getEntry(id))!;
    const entry = structuredClone(before);
    entry.senses[0].definition = definition;
    await api.updateEntry(before, entry);
  }, {id, definition: audioId ? inDefinition(audioId) : {}});

  test('and somebody else replaces it, the new one stays', async ({page}) => {
    const id = await openWithRecording(page);
    await change(page, id, newRecording);
    await page.waitForTimeout(300);
    await button(page, 'Delete recording').click();

    await expect(notRemoved(page)).toBeVisible();
    await page.waitForTimeout(500);
    expect(await recordings(page, id)).toEqual([inDefinition(newRecording)]);
  });

  test('and somebody else removes it, that is no problem', async ({page}) => {
    const id = await openWithRecording(page);
    await change(page, id, '');
    await expect(button(field(page, 'definition'), 'Add audio (Definition: Eng)')).toBeAttached();
    await button(page, 'Delete recording').click();

    await expect(removalQuestion(page)).toBeHidden();
    await expect(notRemoved(page)).toBeHidden();
    expect(await recordings(page, id)).toEqual([{}]);
  });

  test('and another word opens with the same recording, both words keep it', async ({page}) => {
    const id = await openWithRecording(page);
    const otherId = await page.evaluate(async (id) => {
      const api = window.__PLAYWRIGHT_UTILS__.demoApi;
      const other = structuredClone((await api.getEntry(id))!);
      other.id = crypto.randomUUID();
      other.lexemeForm = {seh: 'zzz another word'};
      other.senses[0].id = crypto.randomUUID();
      other.senses[0].entryId = other.id;
      other.senses[0].exampleSentences = [];
      await api.createEntry(other, {includeComplexFormsAndComponents: true, autoAddMainPublication: false});
      return other.id;
    }, id);
    const other = new DemoProjectPage(page).entriesList.entryRows.filter({hasText: 'zzz another word'});
    await other.dispatchEvent('click'); // the dialog covers it
    await expect(field(page, 'lexemeForm').getByRole('textbox', {name: 'Sen'})).toHaveValue('zzz another word');
    await button(page, 'Delete recording').click();
    await expect(notRemoved(page)).toBeVisible();
    await page.waitForTimeout(500);
    expect(await recordings(page, id)).toEqual([inDefinition(oldRecording)]);
    expect(await recordings(page, otherId)).toEqual([inDefinition(oldRecording)]);
  });

  test('and the field turns read-only, it stays', async ({page}) => {
    const id = await openWithRecording(page);
    await setWrite(page, false);
    await button(page, 'Delete recording').click();

    await expect(notRemoved(page)).toBeVisible();
    expect(await recordings(page, id)).toEqual([inDefinition(oldRecording)]);
  });

  for (const [change, expected] of [['the word is deleted', undefined], ['the meaning is deleted', []]] as const) {
    test(`and ${change}, nothing is written`, async ({page}) => {
      const errors: Error[] = [];
      page.on('pageerror', (error) => {
        if (!error.message.includes('ResizeObserver loop completed with undelivered notifications')) errors.push(error);
      });
      const id = await openWithRecording(page);
      await changes[change](page, id);
      await expect(button(field(page, 'definition'), 'Audio options (Definition: Eng)')).toHaveCount(change === 'the word is deleted' ? 1 : 0);
      await page.waitForTimeout(300);
      await button(page, 'Delete recording').click();

      await expect(notRemoved(page)).toBeVisible();
      await page.waitForTimeout(500);
      expect(await recordings(page, id)).toEqual(expected);
      expect(errors).toEqual([]);
    });
  }
});

test('read-only fields only offer recordings that exist', async ({page}) => {
  await openWord(page, [seh, recording], {lexemeForm: {seh: 'tone', [recording.wsId]: oldRecording}});
  await page.evaluate(() => window.__PLAYWRIGHT_UTILS__.setWrite(false));
  await expect(page.getByRole('button', {name: /^Add audio/})).toHaveCount(0);
  await expect(button(page, 'Play audio (Word: Sen)')).toBeVisible();
  await expect(page.getByText('No audio')).toHaveCount(0);
  await button(page, 'Audio options (Word: Sen)').click();
  await expect(page.getByRole('menuitem')).toHaveText(['Save as', 'Show player']);
});

test('a read-only word in several scripts has one button, or none without a recording', async ({page}) => {
  await openWord(page, [latin, recording, arabic], {lexemeForm: {'seh-Arab': 'نغمة', [recording.wsId]: oldRecording}});
  await setWrite(page, false);
  const word = field(page, 'lexemeForm');
  await expect(word.getByRole('button')).toHaveCount(2);
  await expectButtonsIn(word, 'Lat');
  await button(word, 'Audio options (Word: Lat, Ara)').click();
  await expect(page.getByRole('menuitem')).toHaveText(['Save as', 'Show player']);
  await page.keyboard.press('Escape');
  await expect(field(page, 'sentence').getByRole('button')).toHaveCount(0);
});

test('a recording that is replaced while it loads is not played as the new one', async ({page}) => {
  const id = await openWord(page, [seh, recording], {lexemeForm: {[recording.wsId]: 'old'}});
  // The old one takes until finishOld() to load
  await page.evaluate(() => {
    const state = window as unknown as {asked: string[]; finishOld: () => void};
    const api = window.__PLAYWRIGHT_UTILS__.demoApi;
    const old = new Promise<void>((resolve) => (state.finishOld = resolve));
    state.asked = [];
    api.getFileStream = async (mediaUri) => {
      state.asked.push(mediaUri);
      if (mediaUri === 'old') await old;
      return {result: 'Success', stream: {stream: () => Promise.resolve(new Blob(['audio']).stream())}} as unknown as Awaited<ReturnType<typeof api.getFileStream>>;
    };
  });
  const word = field(page, 'lexemeForm');
  await button(word, 'Play audio (Word: Sen)').click();
  await page.evaluate(async ({id, wsId}) => {
    const api = window.__PLAYWRIGHT_UTILS__.demoApi;
    const before = (await api.getEntry(id))!;
    const entry = structuredClone(before);
    entry.lexemeForm = {[wsId]: 'new', seh: 'synced'};
    await api.updateEntry(before, entry);
  }, {id, wsId: recording.wsId});
  await expect(word.getByRole('textbox')).toHaveValue('synced');

  await page.evaluate(() => (window as unknown as {finishOld: () => void}).finishOld());

  await expect.poll(() => page.evaluate(() => (window as unknown as {asked: string[]}).asked)).toEqual(['old', 'new']);
});

for (const width of [360, 1280]) {
  test(`text never runs under the buttons at ${width} px`, async ({page}) => {
    await page.setViewportSize({width, height: 740});
    const long = 'a long sentence that needs several lines in a narrow field '.repeat(6).trim();
    await openWord(page, [seh, recording], {
      lexemeForm: {seh: long, [recording.wsId]: oldRecording},
      sentence: {seh: long, [recording.wsId]: oldRecording},
    });
    const word = field(page, 'lexemeForm');
    const buttons = word.locator('[data-audio-buttons]');
    const textEnd = await word.getByRole('textbox').evaluate((el) => {
      const {right} = el.getBoundingClientRect();
      return right - parseFloat(getComputedStyle(el).paddingInlineEnd);
    });
    expect((await buttons.boundingBox())!.x).toBeGreaterThanOrEqual(textEnd);

    const sentence = field(page, 'sentence');
    const right = await sentence.getByRole('textbox').evaluate((el) => {
      const range = document.createRange();
      range.selectNodeContents(el);
      return Math.max(...[...range.getClientRects()].map((r) => r.right));
    });
    expect((await sentence.locator('[data-audio-buttons]').boundingBox())!.x).toBeGreaterThanOrEqual(right);
    expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBeLessThanOrEqual(width);
  });
}
