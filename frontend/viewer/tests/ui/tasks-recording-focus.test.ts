import {expect, type Page, test} from '@playwright/test';
import {DemoProjectPage} from './demo-project.page';

const AUDIO = 'seh-Zxxx-x-audio';
const PHONE = {width: 390, height: 780};

/** One second */
function silence(): Buffer {
  const wav = Buffer.alloc(8044, 128);
  wav.write('RIFF', 0); wav.writeUInt32LE(8036, 4); wav.write('WAVEfmt ', 8); wav.writeUInt32LE(16, 16);
  wav.writeUInt16LE(1, 20); wav.writeUInt16LE(1, 22); wav.writeUInt32LE(8000, 24); wav.writeUInt32LE(8000, 28);
  wav.writeUInt16LE(1, 32); wav.writeUInt16LE(8, 34); wav.write('data', 36); wav.writeUInt32LE(8000, 40);
  return wav;
}

async function openTask(page: Page, taskId: string) {
  const projectPage = new DemoProjectPage(page);
  await projectPage.goto();
  const {entryId, headword} = await projectPage.api.getEntryWithEnglishGloss();
  await page.evaluate(async (entryId) => {
    const {demoApi} = window.__PLAYWRIGHT_UTILS__;
    const entry = (await demoApi.getEntry(entryId))!;
    await demoApi.updateEntry(entry, {
      ...entry,
      senses: Array.from({length: 5}, (_, i) => {
        const senseId = crypto.randomUUID();
        return {
          ...entry.senses[0], id: senseId, definition: {}, pictures: [], gloss: {en: `meaning ${i}`},
          exampleSentences: [{
            id: crypto.randomUUID(), senseId, translations: [], reference: {spans: []},
            sentence: {seh: {spans: [{text: `Sentence ${i}, ${'long enough for a second line '.repeat(4)}`, ws: 'seh'}]}},
          }],
        };
      }),
    });
  }, entryId);
  await page.evaluate((id) => {
    history.pushState({}, '', `/testing/project-view/tasks?taskId=${id}`);
    window.dispatchEvent(new PopStateEvent('popstate'));
  }, taskId);
  await projectPage.entriesList.entryRows.filter({hasText: headword}).first().click();
  return page.getByRole('dialog');
}

for (const [device, size] of [['a phone', PHONE], ['a computer', {width: 1280, height: 720}]] as const) {
  test(`the sentence to record stays in view and the focus is on the recording, on ${device}`, async ({page}) => {
    await page.setViewportSize(size);
    const popup = await openTask(page, `example-sentence-${AUDIO}`);
    const record = popup.getByRole('button', {name: 'Add audio'});
    await expect(record).toBeFocused();

    for (const step of [0, 1, 2, 3, 4]) {
      const sentence = popup.getByText(`Sentence ${step}`);
      await expect(sentence).toBeInViewport({ratio: 1});
      expect(await sentence.evaluate(el => getComputedStyle(el.parentElement!).backgroundColor)).not.toBe('rgba(0, 0, 0, 0)');
      await expect(record).toBeInViewport({ratio: 1});
      await expect(record).toBeFocused();
      if (step === 4) break;
      // The last field scrolls the rest away
      await popup.getByRole('textbox', {name: 'Fra'}).click();
      await popup.getByRole('button', {name: 'Skip'}).click();
      await expect(popup.getByRole('textbox', {name: 'Fra'})).not.toBeFocused();
    }
  });
}

test('Next after a recording shows the next sentence, with the focus on its recording', async ({page}) => {
  // Without a microphone, messages about it lie over the buttons
  await page.addInitScript(() => {
    navigator.mediaDevices.getUserMedia = () => Promise.resolve(new AudioContext().createMediaStreamDestination().stream);
  });
  await page.setViewportSize(PHONE);
  const popup = await openTask(page, `example-sentence-${AUDIO}`);
  const record = popup.getByRole('button', {name: 'Add audio'});
  for (const step of [0, 1, 2]) {
    await expect(popup.getByText(`Sentence ${step}`)).toBeInViewport({ratio: 1});
    await expect(record).toBeInViewport({ratio: 1});
    await expect(record).toBeFocused();
    await record.press('Enter');
    await page.locator('input[type="file"][accept*="audio"]').setInputFiles({name: 'sentence.wav', mimeType: 'audio/wav', buffer: silence()});
    await page.getByRole('button', {name: 'Save audio'}).click();
    await expect(record).toBeHidden();
    await popup.getByRole('button', {name: 'Next'}).click();
  }
});

for (const field of ['headword', 'lexeme-form', 'citation-form']) {
  test(`the task to record a ${field} starts on the recording, also for the next word`, async ({page}) => {
    await page.setViewportSize(PHONE);
    const popup = await openTask(page, `entry-no-${field}-${AUDIO}`);
    await expect(popup.getByRole('button', {name: 'Add audio'}).first()).toBeFocused();
    const word = await popup.locator('strong').first().textContent();
    await popup.getByRole('button', {name: 'Skip'}).click();
    await expect(popup.locator('strong').first()).not.toHaveText(word!);
    await expect(popup.getByRole('button', {name: 'Add audio'}).first()).toBeFocused();
  });
}
