import {expect, test, type Locator, type Page} from '@playwright/test';
import {DemoProjectPage} from './demo-project.page';

const redDot = 'iVBORw0KGgoAAAANSUhEUgAAAAoAAAAKCAYAAACNMs+9AAAAFUlEQVR42mP8z8BQz0AEYBxVSF+FABJADveWkH6oAAAAAElFTkSuQmCC';
const phone = {width: 360, height: 740};

type Word = {text?: string, sound?: boolean, photo?: 'here' | 'elsewhere'};

/** Only these words, in this order, with real files. Counts what is read and what is played. */
async function openList(page: Page, words: Word[]) {
  await page.addInitScript(() => {
    const counts = {played: 0, paused: 0};
    Object.assign(window, {counts});
    const {play, pause} = HTMLMediaElement.prototype;
    HTMLMediaElement.prototype.play = function (this: HTMLMediaElement) {
      counts.played++;
      return play.call(this);
    };
    HTMLMediaElement.prototype.pause = function (this: HTMLMediaElement) {
      if (!this.paused) counts.paused++;
      return pause.call(this);
    };
  });
  const project = new DemoProjectPage(page);
  await project.goto();
  await page.evaluate(async ({words, redDot}) => {
    const {demoApi} = window.__PLAYWRIGHT_UTILS__;
    const wav = new DataView(new ArrayBuffer(44 + 80_000)); // five seconds
    [0x52494646, 0, 0x57415645, 0x666d7420, 0, 0, 0, 0, 0, 0x64617461].forEach((value, i) => wav.setUint32(i * 4, value));
    [[4, 80_036], [16, 16], [24, 8000], [28, 16000], [40, 80_000]].forEach(([at, value]) => wav.setUint32(at, value, true));
    [[20, 1], [22, 1], [32, 2], [34, 16]].forEach(([at, value]) => wav.setUint16(at, value, true));
    const photo = Uint8Array.from(atob(redDot), char => char.charCodeAt(0));

    const all = await demoApi.getEntries({offset: 0, count: 100000} as never);
    for (const entry of all) await demoApi.deleteEntry(entry.id);
    const template = all.find(entry => entry.senses.length)!;
    const save = async (bytes: BlobPart, type: string, filename: string) =>
      (await demoApi.saveFile(new Blob([bytes], {type}), {filename, mimeType: type} as never)).mediaUri!;
    const reads: [string, boolean][] = [];
    const read = demoApi.getFileStream.bind(demoApi);
    demoApi.getFileStream = async (uri, download) => {
      reads.push([uri, download]);
      const file = await read(uri, download);
      return {...file, fileName: uri.startsWith('demo-upload') ? (soundUris.has(uri) ? 'a.wav' : 'a.png') : file.fileName};
    };
    const soundUris = new Set<string>();
    Object.assign(window, {reads});
    for (const [i, {text, sound, photo: photoIs}] of words.entries()) {
      const id = `${String(i + 1).padStart(8, '0')}-0000-4000-8000-000000000000`;
      const soundUri = sound && await save(wav.buffer, 'audio/wav', `${i}.wav`);
      if (soundUri) soundUris.add(soundUri);
      const mediaUri = photoIs === 'here' ? await save(photo, 'image/png', `${i}.png`) : 'not-on-this-device';
      const pictures = photoIs ? [{id: crypto.randomUUID(), mediaUri, caption: {}}] : [];
      const sense = {...template.senses[0], id: crypto.randomUUID(), entryId: id, gloss: {}, definition: {}, exampleSentences: [], partOfSpeech: undefined, partOfSpeechId: undefined, pictures};
      const lexemeForm = {...(text && {seh: text}), ...(soundUri && {'seh-Zxxx-x-audio': soundUri})};
      await demoApi.createEntry({...template, id, lexemeForm, citationForm: {}, components: [], complexForms: [], senses: [sense]},
        {includeComplexFormsAndComponents: true, autoAddMainPublication: true});
    }
  }, {words, redDot});
  const rows = page.getByRole('table').getByRole('row').and(page.locator(':not([data-skeleton])'));
  await expect(rows.first()).toBeVisible();
  return {
    rows,
    play: page.getByRole('table').getByRole('button', {name: /^(Play|Pause) audio/}),
    counts: () => page.evaluate(() => ({...(window as unknown as {counts: {played: number, paused: number}}).counts})),
    reads: () => page.evaluate(() => (window as unknown as {reads: [string, boolean][]}).reads),
  };
}

/** The button says Pause as soon as it is pressed, while the sound is still being read */
function playing(button: Locator) {
  return button.locator('.i-mdi-pause');
}

test('a word without text shows its photo and can be heard in the list, one at a time', async ({page}) => {
  const {rows, play, counts} = await openList(page, [{sound: true, photo: 'here'}, {sound: true}, {photo: 'here'}]);
  await expect(rows).toHaveCount(3);
  await expect(rows.getByTestId('row-photo')).toHaveCount(2);
  await expect(play).toHaveCount(2);
  expect(await counts()).toEqual({played: 0, paused: 0});

  await play.nth(0).click();
  await expect(play.nth(0)).toHaveAccessibleName('Pause audio (Recorded word)');
  await expect(playing(play.nth(0))).toBeVisible();
  await play.nth(1).click();
  await expect(play.nth(1)).toHaveAccessibleName('Pause audio (Recorded word)');
  await expect(playing(play.nth(1))).toBeVisible();
  await expect(play.nth(0)).toHaveAccessibleName('Play audio (Recorded word)');
  expect(await counts()).toEqual({played: 2, paused: 1});
  await play.nth(1).click();
  await expect(play.nth(1)).toHaveAccessibleName('Play audio (Recorded word)');
  expect(await counts()).toEqual({played: 2, paused: 2});
  await expect(rows.and(page.locator('[aria-selected=true]'))).toHaveCount(0); // it was only listened to
});

test('somebody who knows a word by its photo or sound still finds it after it was written down', async ({page}) => {
  const {rows, play} = await openList(page, [{text: 'goat', sound: true, photo: 'here'}, {text: 'house', photo: 'elsewhere'}, {text: 'tree'}]);
  await expect(rows.filter({hasText: 'goat'}).getByTestId('row-photo')).toBeVisible();
  await expect(play).toHaveCount(1);
  await expect(play).toHaveAccessibleName('Play audio (goat)');
  await expect(rows.filter({hasText: 'tree'}).locator('img')).toHaveCount(0);
  await expect(page.getByTestId('no-row-photo')).toHaveCount(0);
});

test('nothing is downloaded for the list, and a sound is only read when it is played', async ({page}) => {
  const {play, reads} = await openList(page, [{sound: true, photo: 'elsewhere'}, {photo: 'here'}]);
  await expect(page.getByTestId('row-photo')).toHaveCount(1);
  await expect(page.getByTestId('no-row-photo')).toHaveCount(1);
  expect((await reads()).map(([, download]) => download)).toEqual([false, false]);
  await play.click();
  await expect(play).toHaveAccessibleName(/^Pause/);
  expect((await reads()).at(-1)![1]).toBe(true);
});

test('only the photos of rows that stay on screen are read', async ({page}) => {
  const {rows, reads} = await openList(page, Array.from({length: 300}, () => ({photo: 'here' as const})));
  await expect(rows.getByTestId('row-photo').first()).toBeVisible();
  const atFirst = (await reads()).length;
  expect(atFirst).toBeLessThan(40);
  // Flinging: rows come and go within a moment. On the app's clock, because WebKit on CI can need half a second to draw
  // each step, and then every row does stay.
  await rows.first().hover();
  await page.clock.install();
  await page.clock.pauseAt(Date.now() + 60_000);
  const {vlist} = new DemoProjectPage(page).entriesList;
  const beforeFling = (await reads()).length;
  for (let i = 1; i <= 15; i++) {
    await page.mouse.wheel(0, 600);
    await expect.poll(() => vlist.evaluate(list => list.scrollTop)).toBeGreaterThan(i * 600 - 100);
    await page.clock.runFor(16);
  }
  expect((await reads()).length).toBe(beforeFling);
  await page.clock.resume();
  await expect(rows.getByTestId('row-photo').first()).toBeVisible();
  await page.waitForTimeout(500);
  const read = (await reads()).length;
  expect(read).toBeGreaterThan(beforeFling);
  expect(read).toBeLessThan(120);
  await expect(page.getByTestId('no-row-photo')).toHaveCount(0);
});

test('a sound that cannot be read says so, and can be tried again', async ({page}) => {
  const {play} = await openList(page, [{sound: true}]);
  await page.evaluate(() => {
    const {demoApi} = window.__PLAYWRIGHT_UTILS__;
    const read = demoApi.getFileStream.bind(demoApi);
    let failed = false;
    demoApi.getFileStream = (uri, download) => failed ? read(uri, download) : (failed = true, Promise.resolve({result: 'Offline'} as never));
  });
  await play.click();
  await expect(page.getByText('Offline, unable to download')).toBeVisible();
  await expect(play.locator('.i-mdi-cloud-off-outline')).toBeVisible();
  await play.click();
  await expect(play).toHaveAccessibleName(/^Pause/);
});

test('the arrow keys lead from a row to its sound and back', async ({page}) => {
  const {rows, play} = await openList(page, [{sound: true}, {sound: true}]);
  await expect(rows).toHaveCount(2);
  await expect(async () => { // the list may still be loading what was just added
    await rows.first().focus();
    await page.keyboard.press('ArrowRight');
    await expect(play.first()).toBeFocused({timeout: 200});
  }).toPass();
  await page.keyboard.press('Enter');
  await expect(play.first()).toHaveAccessibleName(/^Pause/);
  await page.keyboard.press('ArrowLeft');
  await expect(rows.first()).toBeFocused();
});

test.describe('on a phone', () => {
  test.use({viewport: phone, hasTouch: true, isMobile: true});

  test('scrolling, a long press and opening a word never start a sound, and opening it ends one', async ({page, browserName}) => {
    const {rows, play, counts} = await openList(page, Array.from({length: 30}, () => ({sound: true})));
    const box = (await play.nth(3).boundingBox())!;
    expect(box.width).toBeGreaterThanOrEqual(44);
    expect(box.height).toBeGreaterThanOrEqual(44);
    const x = box.x + box.width / 2;
    const y = box.y + box.height / 2;

    // Only Chromium lets a test move a finger
    if (browserName === 'chromium') {
      const touch = await page.context().newCDPSession(page);
      // A finger that lands on a button and moves
      await touch.send('Input.dispatchTouchEvent', {type: 'touchStart', touchPoints: [{x, y}]});
      for (let moved = 10; moved <= 150; moved += 10) {
        await touch.send('Input.dispatchTouchEvent', {type: 'touchMove', touchPoints: [{x, y: y - moved}]});
      }
      await touch.send('Input.dispatchTouchEvent', {type: 'touchEnd', touchPoints: []});
      await expect.poll(async () => (await rows.first().boundingBox())?.y ?? -1).toBeLessThan(0);
      expect((await counts()).played).toBe(0);

      // The list rolls on for a moment, and then another button is near there, or the space between two
      let top = NaN;
      await expect.poll(async () => {
        const before = top;
        top = (await rows.first().boundingBox())?.y ?? NaN;
        return top === before;
      }).toBe(true);
      const held = await play.evaluateAll((buttons, y) => {
        const boxes = buttons.map(button => button.getBoundingClientRect());
        return boxes.map(({top, bottom}) => (top + bottom) / 2).find(middle => middle > y - 100)!;
      }, y);
      await touch.send('Input.dispatchTouchEvent', {type: 'touchStart', touchPoints: [{x, y: held}]});
      await page.waitForTimeout(1000);
      await touch.send('Input.dispatchTouchEvent', {type: 'touchEnd', touchPoints: []});
      await expect(page.getByRole('menuitem', {name: /Delete/}).or(page.getByRole('button', {name: /Delete/})).first()).toBeVisible();
      await page.waitForTimeout(300);
      expect((await counts()).played).toBe(0);
      await page.keyboard.press('Escape');
      await expect(page.getByText(/^Delete (word|entry)$/i)).toBeHidden();
    }

    await play.nth(5).tap();
    await expect(page.getByRole('button', {name: /^Pause audio/})).toBeVisible();
    await expect(playing(play.nth(5))).toBeVisible();
    await rows.nth(5).tap({position: {x: 60, y: 20}});
    await expect(page.locator('[data-field-id="lexemeForm"]')).toBeVisible();
    expect(await counts()).toEqual({played: 1, paused: 1});
  });
});

for (const viewport of [phone, {width: 1280, height: 720}]) {
  test(`a word from right to left lies beside its photo and button, not under them, ${viewport.width} wide`, async ({page}) => {
    await page.setViewportSize(viewport);
    const {rows, play} = await openList(page, [{text: 'قاموس الكلمات '.repeat(12), sound: true, photo: 'here'}]);
    const word = rows.first().locator('[data-ws="seh"]').first();
    await expect(word).toContainText('قاموس');
    const photo = (await rows.first().getByTestId('row-photo').boundingBox())!;
    const button = (await play.boundingBox())!;
    const lines = await word.evaluate((element) => {
      const range = document.createRange();
      range.selectNodeContents(element);
      return [...range.getClientRects()].map(({left, right}) => ({left, right}));
    });
    expect(lines.length).toBeGreaterThan(0);
    for (const box of [photo, button]) {
      expect(lines.every(({left, right}) => right <= box.x + 1 || left >= box.x + box.width - 1)).toBe(true);
    }
  });
}
