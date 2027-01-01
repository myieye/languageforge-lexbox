import {expect, type Page} from '@playwright/test';
import type {IEntry} from '$lib/dotnet-types';
import {DemoProjectPage} from './demo-project.page';

/** A microphone that hums, because the test browsers have none */
export async function openPage(page: Page, hasKeyboard = false, canRecord = true) {
  await page.addInitScript((canRecord) => {
    const hasRecorder = !!window.MediaRecorder;
    if (!canRecord) Object.defineProperty(window, 'MediaRecorder', {value: undefined});
    // WebKit on Linux has no recorder, unlike the one on phones. This one hands over a second of silence.
    else if (!window.MediaRecorder) window.MediaRecorder = class {
      state = 'inactive';
      mimeType = 'audio/wav';
      onstart?: () => void;
      onstop?: () => void;
      ondataavailable?: (event: {data: Blob}) => void;
      start() {
        this.state = 'recording';
        setTimeout(() => this.onstart?.());
      }
      stop() {
        this.state = 'inactive';
        const wav = new DataView(new ArrayBuffer(16044));
        [0x52494646, 0, 0x57415645, 0x666d7420, 0, 0, 0, 0, 0, 0x64617461].forEach((value, i) => wav.setUint32(i * 4, value));
        const sizes = [[4, 16036], [16, 16], [24, 8000], [28, 16000], [40, 16000]];
        sizes.forEach(([at, value]) => wav.setUint32(at, value, true));
        [[20, 1], [22, 1], [32, 2], [34, 16]].forEach(([at, value]) => wav.setUint16(at, value, true));
        setTimeout(() => {
          this.ondataavailable?.({data: new Blob([wav], {type: this.mimeType})});
          this.onstop?.();
        });
      }
    } as unknown as typeof MediaRecorder;
    MediaDevices.prototype.getUserMedia = () => {
      if (!hasRecorder) return Promise.resolve({getTracks: () => []} as unknown as MediaStream);
      const context = new AudioContext();
      const tone = context.createOscillator();
      const output = context.createMediaStreamDestination();
      tone.connect(output);
      tone.start();
      ((window as {microphones?: MediaStreamTrack[]}).microphones ??= []).push(...output.stream.getTracks());
      return Promise.resolve(output.stream);
    };
  }, canRecord);
  const project = new DemoProjectPage(page);
  await project.goto();
  await page.goto('/testing/project-view/add-words');
  await page.waitForFunction(() => window.__PLAYWRIGHT_UTILS__?.demoApi);
  await page.evaluate((value) => window.__PLAYWRIGHT_UTILS__.setHasHardwareKeyboard(value), hasKeyboard);
  return {
    record: page.getByRole('button', {name: 'Record a word'}),
    stop: page.getByRole('button', {name: 'Stop recording'}),
    card: page.getByTestId('word-card'),
    list: page.getByTestId('added-words').getByRole('listitem'),
    word: page.getByRole('textbox', {name: /^Word /}),
    gloss: page.getByRole('textbox', {name: /^Meaning /}),
  };
}

export async function find(page: Page, matches: (entry: IEntry) => boolean): Promise<IEntry[]> {
  const entries = await page.evaluate(() => window.__PLAYWRIGHT_UTILS__.demoApi.getEntries({offset: 0, count: 100000} as never));
  return entries.filter(matches);
}

export async function say(ui: Awaited<ReturnType<typeof openPage>>, page: Page) {
  await ui.record.click();
  await expect(ui.stop).toBeVisible();
  await page.waitForTimeout(700); // the length of a word
  await ui.stop.click();
  await expect(ui.record).toBeVisible();
}
