import {expect, test, type Page} from '@playwright/test';
import type {IEntry} from '$lib/dotnet-types';
import {DemoProjectPage} from './demo-project.page';

const phone = {width: 390, height: 780};
const redDot = Buffer.from('iVBORw0KGgoAAAANSUhEUgAAAAoAAAAKCAYAAACNMs+9AAAAFUlEQVR42mP8z8BQz0AEYBxVSF+FABJADveWkH6oAAAAAElFTkSuQmCC', 'base64');

/** A microphone that hums, because the test browsers have none */
async function openPage(page: Page, hasKeyboard = false, canRecord = true) {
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
    word: page.getByLabel(/^Word /),
    gloss: page.getByLabel(/^Meaning /),
  };
}

async function find(page: Page, matches: (entry: IEntry) => boolean): Promise<IEntry[]> {
  const entries = await page.evaluate(() => window.__PLAYWRIGHT_UTILS__.demoApi.getEntries({offset: 0, count: 100000} as never));
  return entries.filter(matches);
}

async function countPlaying(page: Page) {
  await page.evaluate(() => {
    const play = HTMLMediaElement.prototype.play;
    HTMLMediaElement.prototype.play = function (this: HTMLMediaElement) {
      document.documentElement.dataset.played = String(Number(document.documentElement.dataset.played ?? 0) + 1);
      return play.call(this);
    };
  });
  return () => page.evaluate(() => Number(document.documentElement.dataset.played ?? 0));
}

async function say(ui: Awaited<ReturnType<typeof openPage>>, page: Page) {
  await ui.record.click();
  await expect(ui.stop).toBeVisible();
  await page.waitForTimeout(700); // the length of a word
  await ui.stop.click();
  await expect(ui.record).toBeVisible();
}

/** Until answerSearch, nobody knows whether a typed word is in the dictionary already */
async function stallSearch(page: Page) {
  await page.evaluate(() => {
    const {demoApi} = window.__PLAYWRIGHT_UTILS__;
    const search = demoApi.searchEntries.bind(demoApi);
    const answer = new Promise<void>(resolve => ((window as {answerSearch?: () => void}).answerSearch = resolve));
    demoApi.searchEntries = (...args) => answer.then(() => search(...args));
  });
}

const answerSearch = (page: Page) => page.evaluate(() => (window as {answerSearch?: () => void}).answerSearch!());

async function enter({word, gloss}: Awaited<ReturnType<typeof openPage>>, text: string, meaning: string) {
  await word.fill(text);
  await word.press('Enter');
  await gloss.fill(meaning);
  await gloss.press('Enter');
  await expect(word).toHaveValue('');
}

/** Of the words that a test added: the text, the meanings, how many photos, and whether it has a sound */
async function withFiles(page: Page) {
  return (await find(page, ({lexemeForm, senses}) => !!lexemeForm.seh?.startsWith('zz') || !lexemeForm.seh && senses.some(({pictures}) => pictures.length)))
    .map(({lexemeForm, senses}) => [lexemeForm.seh, senses.map(({gloss}) => gloss.en), senses.flatMap(({pictures}) => pictures).length, !!lexemeForm['seh-Zxxx-x-audio']])
    .sort((a, b) => String(a[0]).localeCompare(String(b[0])));
}

test.describe('on a phone', () => {
  test.use({viewport: phone});

  test('two taps a word, and it plays itself back', async ({page}) => {
    const ui = await openPage(page);
    const before = await page.evaluate(() => window.__PLAYWRIGHT_UTILS__.demoApi.countEntries());
    await say(ui, page);
    await expect(ui.card.getByRole('button', {name: 'Pause'})).toBeVisible();
    await say(ui, page);
    await expect(ui.list).toHaveCount(1);
    await expect(ui.card).toHaveAttribute('data-status', 'saved', {timeout: 30_000});
    await expect(ui.list.getByRole('button')).toHaveAttribute('data-status', 'saved');
    expect(await page.evaluate(() => window.__PLAYWRIGHT_UTILS__.demoApi.countEntries())).toBe(before + 2);
  });

  test('holding the button records until it is let go', async ({page}) => {
    const ui = await openPage(page);
    await ui.record.hover();
    await page.mouse.down();
    await expect(ui.stop).toBeVisible();
    await page.waitForTimeout(1000);
    await page.mouse.move(10, 300); // the finger slips off
    await page.mouse.up();
    await expect(ui.record).toBeVisible();
    await expect(ui.card.getByRole('button', {name: 'Pause'})).toBeVisible();
    await expect(ui.card).toHaveAttribute('data-status', 'saved', {timeout: 30_000});
  });

  test('a device that cannot record is not asked to turn on audio', async ({page}) => {
    const ui = await openPage(page, false, false);
    await expect(page.getByRole('button', {name: 'Add a photo'})).toBeVisible();
    await expect(ui.record).toBeHidden();
    await expect(page.getByRole('button', {name: /audio/i})).toBeHidden();
  });

  test('a photo and then its word are one word', async ({page}) => {
    const ui = await openPage(page);
    await page.getByTestId('photo-file').setInputFiles({name: 'goat.png', mimeType: 'image/png', buffer: redDot});
    await expect(ui.card.getByRole('img', {name: 'Photo of the word'})).toBeVisible();
    await say(ui, page);
    await expect(ui.card.getByRole('img', {name: 'Photo of the word'})).toBeVisible();
    await expect(ui.card).toHaveAttribute('data-status', 'saved', {timeout: 30_000});
    await expect(ui.list).toHaveCount(0);
    const [entry] = await find(page, ({lexemeForm}) => /lexemeForm_.*flac|demo-upload/.test(lexemeForm['seh-Zxxx-x-audio'] ?? '') && !lexemeForm.seh);
    expect(entry.senses[0].pictures).toHaveLength(1);
  });

  test('a topic is chosen by its picture', async ({page}) => {
    const ui = await openPage(page);
    await page.getByRole('button', {name: 'Choose a topic'}).click();
    await page.locator('[data-topic]').first().click();
    await expect(page.getByRole('dialog')).toBeHidden();
    await page.getByTestId('photo-file').setInputFiles({name: 'goat.png', mimeType: 'image/png', buffer: redDot});
    await expect(ui.card).toHaveAttribute('data-status', 'saved');
    const [entry] = await find(page, ({senses, lexemeForm}) => !Object.keys(lexemeForm).length && !!senses[0]?.pictures.length);
    expect(entry.senses[0].semanticDomains).toHaveLength(1);
  });

  test('typing starts with the keyboard button', async ({page}) => {
    const ui = await openPage(page);
    await expect(ui.word).toBeHidden();
    await page.getByRole('button', {name: 'Type a word'}).click();
    await expect(ui.word).toBeFocused();
    await expect(ui.record).toBeInViewport();
  });

  test('a hidden page keeps what was said so far', async ({page}) => {
    const ui = await openPage(page);
    const timesPlayed = await countPlaying(page);
    await ui.record.click();
    await expect(ui.stop).toBeVisible();
    await page.waitForTimeout(700);
    await page.evaluate(() => {
      Object.defineProperty(document, 'hidden', {value: true});
      document.dispatchEvent(new Event('visibilitychange'));
    });
    await expect(ui.card).toHaveAttribute('data-status', 'saved', {timeout: 30_000});
    expect(await timesPlayed()).toBe(0); // not into the phone call
  });

  test('a removed word can be put back', async ({page}) => {
    const ui = await openPage(page);
    await page.getByTestId('photo-file').setInputFiles({name: 'goat.png', mimeType: 'image/png', buffer: redDot});
    await ui.card.getByRole('button', {name: 'Remove this word'}).click();
    await expect(ui.card).toBeHidden();
    await page.getByRole('button', {name: 'Put the word back'}).click();
    await expect(ui.card.getByRole('img')).toBeVisible();
  });
});

test.describe('on a computer', () => {
  test('word, Enter, meaning, Enter', async ({page}) => {
    const ui = await openPage(page, true);
    await expect(ui.word).toBeFocused();
    for (const [word, gloss] of [['zzkali', 'fierce'], ['-zzangaza', 'shine'], ['zzmwezi', 'moon']]) {
      await page.keyboard.type(word);
      await page.keyboard.press('Enter');
      await page.keyboard.type(gloss);
      await page.keyboard.press('Enter');
      await expect(ui.word).toBeFocused();
      await expect(ui.word).toHaveValue('');
    }
    await expect.poll(async () => (await find(page, ({lexemeForm}) => !!lexemeForm.seh?.startsWith('zz')))
      .map(({lexemeForm, morphType, senses}) => [lexemeForm.seh, morphType, senses[0]?.gloss.en]).sort())
      .toEqual([['zzangaza', 'Suffix', 'shine'], ['zzkali', 'Stem', 'fierce'], ['zzmwezi', 'Stem', 'moon']]);
  });

  test('the same word with the same meaning is not added again', async ({page}) => {
    const ui = await openPage(page, true);
    await page.evaluate(() => {
      // Calls to .NET fail when an argument is missing
      const {demoApi} = window.__PLAYWRIGHT_UTILS__;
      const search = demoApi.searchEntries.bind(demoApi);
      demoApi.searchEntries = (...args) => args.length < 2 ? Promise.reject(new Error('missing argument')) : search(...args);
    });
    for (let i = 0; i < 2; i++) {
      await ui.word.fill('zzkali');
      await ui.word.press('Enter');
      await ui.gloss.fill('fierce');
      await ui.gloss.press('Enter');
      await expect(ui.card).toHaveAttribute('data-status', 'saved');
      await expect.poll(async () => (await find(page, ({lexemeForm}) => lexemeForm.seh === 'zzkali'))[0]?.senses[0]?.gloss.en).toBe('fierce');
    }
    await expect(page.getByText('"zzkali" (fierce) is already in the dictionary.')).toBeVisible();
    expect(await find(page, ({lexemeForm}) => lexemeForm.seh === 'zzkali')).toHaveLength(1);
    await page.getByRole('button', {name: 'Add anyway'}).click();
    await expect.poll(async () => (await find(page, ({lexemeForm}) => lexemeForm.seh === 'zzkali')).length).toBe(2);
  });

  test('the same word and meaning twice without a pause is one word', async ({page}) => {
    const ui = await openPage(page, true);
    await page.evaluate(() => {
      const {demoApi} = window.__PLAYWRIGHT_UTILS__;
      for (const name of ['createEntry', 'updateEntry'] as const) {
        const call = demoApi[name].bind(demoApi) as (...args: unknown[]) => Promise<IEntry>;
        demoApi[name] = async (...args: unknown[]) => {
          await new Promise(resolve => setTimeout(resolve, 300));
          return call(...args);
        };
      }
    });
    for (let i = 0; i < 2; i++) {
      await ui.word.fill('zzkali');
      await ui.word.press('Enter');
      await ui.gloss.fill('fierce');
      await ui.gloss.press('Enter');
    }
    await expect(page.getByText('"zzkali" (fierce) is already in the dictionary.')).toBeVisible();
    expect(await find(page, ({lexemeForm}) => lexemeForm.seh === 'zzkali')).toHaveLength(1);
  });

  test('meanings that differ in an accent are two', async ({page}) => {
    const ui = await openPage(page, true);
    for (const gloss of ['péché', 'pêche']) {
      await ui.word.fill('zzkali');
      await ui.word.press('Enter');
      await ui.gloss.fill(gloss);
      await ui.gloss.press('Enter');
      await expect.poll(async () => (await find(page, ({senses}) => senses[0]?.gloss.en === gloss)).length).toBe(1);
    }
  });

  test('half-typed text is still there after a reload', async ({page}) => {
    const ui = await openPage(page, true);
    await ui.word.fill('zzha');
    await page.reload();
    await expect(ui.word).toHaveValue('zzha');
  });

  test('nothing else can be pressed while recording, and the page can be left', async ({page}) => {
    const ui = await openPage(page, true);
    await page.getByTestId('photo-file').setInputFiles({name: 'goat.png', mimeType: 'image/png', buffer: redDot});
    await expect(ui.card).toHaveAttribute('data-status', 'saved');
    const timesPlayed = await countPlaying(page);
    await ui.record.click();
    await expect(ui.stop).toBeVisible();
    await expect(page.locator('[inert]', {has: ui.card})).toBeVisible();
    await page.waitForTimeout(700);
    await page.getByRole('button', {name: 'Browse'}).click();
    await expect(ui.stop).toBeHidden();
    await expect.poll(async () => (await find(page, ({lexemeForm, senses}) => !!lexemeForm['seh-Zxxx-x-audio'] && !!senses[0]?.pictures?.length)).length,
      {timeout: 30_000}).toBe(1);
    expect(await timesPlayed()).toBe(0);
    expect(await page.evaluate(() => ((window as {microphones?: MediaStreamTrack[]}).microphones ?? []).map(({readyState}) => readyState))).not.toContain('live');
  });

  const typed = async (page: Page) => (await find(page, ({lexemeForm}) => !!lexemeForm.seh?.startsWith('zz')))
    .map(({lexemeForm, senses}) => [lexemeForm.seh, senses[0]?.gloss.en]).sort();

  for (const reload of [false, true]) {
    test(`a meaning typed after ${reload ? 'the app was closed' : 'the page was left'} still goes to its word`, async ({page}) => {
      const ui = await openPage(page, true);
      await ui.word.fill('zzkali');
      await ui.word.press('Enter');
      await expect(ui.card).toHaveAttribute('data-status', 'saved');
      if (reload) {
        // The demo forgets its words, so the dictionary gets this one back
        const [entry] = await find(page, ({lexemeForm}) => lexemeForm.seh === 'zzkali');
        await page.reload();
        await page.waitForFunction(() => window.__PLAYWRIGHT_UTILS__?.demoApi);
        await page.evaluate((value) => window.__PLAYWRIGHT_UTILS__.demoApi.createEntry(value, {includeComplexFormsAndComponents: true, autoAddMainPublication: false}), entry);
      } else {
        await page.getByRole('button', {name: 'Browse'}).click();
        await expect(ui.word).toBeHidden();
        await page.getByRole('button', {name: 'Add words'}).click();
      }
      await expect(ui.word).toHaveValue('zzkali');
      await ui.gloss.fill('fierce');
      await ui.gloss.press('Enter');
      await expect.poll(() => typed(page)).toEqual([['zzkali', 'fierce']]);
    });
  }

  test('a meaning typed after the page was left goes to the own word, not to the one that somebody else wrote for the photo', async ({page}) => {
    const ui = await openPage(page, true);
    await page.getByTestId('photo-file').setInputFiles({name: 'goat.png', mimeType: 'image/png', buffer: redDot});
    await expect(ui.card.getByRole('img', {name: 'Photo of the word'})).toBeVisible();
    await expect(ui.card).toHaveAttribute('data-status', 'saved');
    const [entry] = await find(page, ({lexemeForm, senses}) => !lexemeForm.seh && senses.some(({pictures}) => pictures.length));
    await page.evaluate(async (entry) => {
      const after = structuredClone(entry);
      after.lexemeForm.seh = 'zzbuzi';
      after.senses[0].gloss.en = 'goat';
      await window.__PLAYWRIGHT_UTILS__.demoApi.updateEntry(entry, after);
    }, entry);
    await ui.word.fill('zzmbuzi');
    await ui.word.press('Enter');
    await expect.poll(() => withFiles(page)).toHaveLength(2);
    await page.getByRole('button', {name: 'Browse'}).click();
    await expect(ui.word).toBeHidden();
    await page.getByRole('button', {name: 'Add words'}).click();
    await expect(ui.word).toHaveValue('zzmbuzi');
    await ui.gloss.fill('billy goat');
    await ui.gloss.press('Enter');
    await expect.poll(() => withFiles(page)).toEqual([['zzbuzi', ['goat'], 1, false], ['zzmbuzi', ['billy goat'], 1, false]]);
  });

  test('an emptied field starts another word, and corrected text does not', async ({page}) => {
    const ui = await openPage(page, true);
    for (const word of ['zzkal', 'zzkali', '', 'zzmwezi']) {
      await ui.word.fill(word);
      await ui.word.press('Enter');
    }
    await expect.poll(() => typed(page)).toEqual([['zzkali', undefined], ['zzmwezi', undefined]]);
  });

  test('a word corrected to a suffix is one', async ({page}) => {
    const ui = await openPage(page, true);
    await page.evaluate(() => {
      // As in a real project
      const {demoApi} = window.__PLAYWRIGHT_UTILS__;
      const update = demoApi.updateEntry.bind(demoApi);
      demoApi.updateEntry = async (before, after) => {
        const current = await demoApi.getEntry(after.id);
        if (current && current.morphType !== after.morphType) throw new Error('Cannot change the morph type');
        return update(before, after);
      };
    });
    for (const word of ['zzanga', '-zzanga']) {
      await ui.word.fill(word);
      await ui.word.press('Enter');
      await expect(ui.card).toHaveAttribute('data-status', 'saved');
    }
    await ui.gloss.fill('shine');
    await ui.gloss.press('Enter');
    await expect.poll(() => typed(page)).toEqual([['zzanga', 'shine']]);
    const [entry] = await find(page, ({lexemeForm}) => lexemeForm.seh === 'zzanga');
    expect(entry.morphType).toBe('Suffix');
  });

  test('a removed word is gone once the page is left', async ({page}) => {
    const ui = await openPage(page, true);
    await ui.word.fill('zzkali');
    await ui.word.press('Enter');
    await expect(ui.card).toHaveAttribute('data-status', 'saved');
    await ui.card.getByRole('button', {name: 'Remove this word'}).click();
    expect(await typed(page)).toHaveLength(1);
    await page.getByRole('button', {name: 'Browse'}).click();
    await expect.poll(() => typed(page)).toEqual([]);
    await page.getByRole('button', {name: 'Add words'}).click();
    await expect(ui.word).toHaveValue('zzkali');
    await page.waitForTimeout(3000);
    expect(await typed(page)).toEqual([]);
  });

  test('a word removed before its meaning is typed is added again with it', async ({page}) => {
    const ui = await openPage(page, true);
    await ui.word.fill('zzkali');
    await ui.word.press('Enter');
    await ui.card.getByRole('button', {name: 'Remove this word'}).click();
    await ui.gloss.fill('fierce');
    await ui.gloss.press('Enter');
    await expect.poll(() => typed(page)).toEqual([['zzkali', 'fierce']]);
  });

  test('Enter adds a removed word again while the field still has it', async ({page}) => {
    const ui = await openPage(page, true);
    await ui.word.fill('zzkali');
    await ui.word.press('Enter');
    await ui.card.getByRole('button', {name: 'Remove this word'}).click();
    await expect(ui.card).toBeHidden();
    await ui.word.press('Enter');
    await expect(ui.card).toContainText('zzkali');
    await expect.poll(async () => (await typed(page)).map(([word]) => word)).toEqual(['zzkali']);
  });

  test('a word removed before the backend answered does not come back with its text in the field', async ({page}) => {
    const ui = await openPage(page, true);
    await stallSearch(page);
    await ui.word.fill('zzkali');
    await ui.word.press('Enter');
    await ui.card.getByRole('button', {name: 'Remove this word'}).click();
    await expect(ui.card).toBeHidden();
    const photo = {name: 'photo.png', mimeType: 'image/png', buffer: redDot};
    await page.getByTestId('photo-file').setInputFiles(photo);
    await expect(ui.card).toHaveAttribute('data-status', 'saved');
    await page.reload();
    await page.waitForFunction(() => window.__PLAYWRIGHT_UTILS__?.demoApi);
    await expect(ui.word).toHaveValue('zzkali');
    await page.waitForTimeout(500); // or it would come back after this
    await page.getByTestId('photo-file').setInputFiles(photo);
    await expect(ui.card).toHaveAttribute('data-status', 'saved');
    expect(await typed(page)).toEqual([]);
    await ui.word.press('Enter');
    await expect.poll(async () => (await typed(page)).map(([word]) => word)).toEqual(['zzkali']);
  });

  test('a meaning goes to a word that was put back, also after the page was left', async ({page}) => {
    const ui = await openPage(page, true);
    await ui.word.fill('zzkali');
    await ui.word.press('Enter');
    await expect(ui.card).toHaveAttribute('data-status', 'saved');
    await ui.card.getByRole('button', {name: 'Remove this word'}).click();
    await page.getByRole('button', {name: 'Put the word back'}).click();
    await expect(ui.card).toHaveAttribute('data-status', 'saved');
    await page.getByRole('button', {name: 'Browse'}).click();
    await page.getByRole('button', {name: 'Add words'}).click();
    await expect(ui.word).toHaveValue('zzkali');
    await ui.gloss.fill('fierce');
    await ui.gloss.press('Enter');
    await expect.poll(() => typed(page)).toEqual([['zzkali', 'fierce']]);
  });

  test('the app closes while looking for the word: it is saved at the next start', async ({page}) => {
    const ui = await openPage(page, true);
    await page.evaluate(() => { window.__PLAYWRIGHT_UTILS__.demoApi.searchEntries = () => new Promise(() => {}); });
    for (const [word, gloss] of [['zzkali', 'fierce'], ['zzmwezi', 'moon']]) {
      await ui.word.fill(word);
      await ui.word.press('Enter');
      await ui.gloss.fill(gloss);
      await ui.gloss.press('Enter');
      await expect(ui.word).toHaveValue('');
    }
    await page.waitForTimeout(200);
    await page.reload();
    await page.waitForFunction(() => window.__PLAYWRIGHT_UTILS__?.demoApi);
    await expect.poll(() => typed(page)).toEqual([['zzkali', 'fierce'], ['zzmwezi', 'moon']]);
  });

  test('the app closes while looking for a word that the dictionary has: it is not added again, and that is told', async ({page}) => {
    const ui = await openPage(page, true);
    // The demo forgets what a test added
    const [{id, lexemeForm, senses}] = await find(page, ({lexemeForm, senses}) => /^\w+$/.test(lexemeForm.seh ?? '') && !!senses[0]?.gloss.en);
    const same = () => find(page, entry => entry.lexemeForm.seh === lexemeForm.seh).then(entries => entries.map(entry => entry.id));
    const before = await same();
    expect(before).toContain(id);
    await page.evaluate(() => { window.__PLAYWRIGHT_UTILS__.demoApi.searchEntries = () => new Promise(() => {}); });
    await enter(ui, lexemeForm.seh, senses[0].gloss.en);
    await page.waitForTimeout(200);
    await page.reload();
    await page.waitForFunction(() => window.__PLAYWRIGHT_UTILS__?.demoApi);
    await expect(page.getByRole('status').filter({hasText: `"${lexemeForm.seh}"`})).toContainText('is already in the dictionary.');
    await expect(page.getByRole('button', {name: 'Add anyway'})).toBeVisible();
    await expect(ui.list).toHaveCount(0);
    expect(await same()).toEqual(before);
  });

  test('the app closes before a word that the dictionary has gets its new meaning: that is one more word', async ({page}) => {
    const ui = await openPage(page, true);
    const [{lexemeForm}] = await find(page, ({lexemeForm, senses}) => /^\w+$/.test(lexemeForm.seh ?? '') && !!senses[0]?.gloss.en);
    const meanings = () => find(page, entry => entry.lexemeForm.seh === lexemeForm.seh).then(entries => entries.map(({senses}) => senses[0].gloss.en));
    const before = await meanings();
    await stallSearch(page);
    await ui.word.fill(lexemeForm.seh);
    await ui.word.press('Enter');
    await expect(ui.card).toBeVisible();
    await page.waitForTimeout(200);
    await page.reload();
    await page.waitForFunction(() => window.__PLAYWRIGHT_UTILS__?.demoApi);
    await expect(page.getByRole('button', {name: 'Add anyway'})).toBeVisible();
    await ui.gloss.fill('zzriver');
    await ui.gloss.press('Enter');
    await expect(page.getByRole('button', {name: 'Add anyway'})).toBeHidden();
    await expect.poll(meanings).toEqual([...before, 'zzriver']);
  });

  test('the app closes before a word with a topic is saved: it is saved at the next start', async ({page}) => {
    const ui = await openPage(page, true);
    await page.getByRole('button', {name: /^(Choose|Select) a topic$/}).click();
    await page.locator('[data-topic]').first().click();
    await expect(page.getByRole('dialog')).toBeHidden();
    await page.evaluate(() => { window.__PLAYWRIGHT_UTILS__.demoApi.createEntry = () => new Promise(() => {}); });
    await ui.word.fill('zzkali');
    await ui.word.press('Enter');
    await ui.gloss.fill('fierce');
    await ui.gloss.press('Enter');
    await expect(ui.card).toContainText('fierce');
    await page.waitForTimeout(200);
    await page.reload();
    await page.waitForFunction(() => window.__PLAYWRIGHT_UTILS__?.demoApi);
    await expect.poll(() => find(page, ({lexemeForm}) => Object.values(lexemeForm).includes('zzkali'))).toMatchObject(
      [{senses: [{gloss: {en: 'fierce'}, semanticDomains: [{}]}]}]);
  });

  test('a photo taken while the backend does not answer goes to the last word typed', async ({page}) => {
    const ui = await openPage(page, true);
    await stallSearch(page);
    await enter(ui, 'zzkali', 'fierce');
    await enter(ui, 'zzmwezi', 'moon');
    await page.getByTestId('photo-file').setInputFiles({name: 'photo.png', mimeType: 'image/png', buffer: redDot});
    await expect(ui.card.getByRole('img', {name: 'Photo of the word'})).toBeVisible();
    await answerSearch(page);
    await expect.poll(() => withFiles(page)).toEqual([['zzkali', ['fierce'], 0, false], ['zzmwezi', ['moon'], 1, false]]);
  });

  test('a recording made while the backend does not answer goes to the last word typed', async ({page}) => {
    const ui = await openPage(page, true);
    await stallSearch(page);
    await enter(ui, 'zzkali', 'fierce');
    await enter(ui, 'zzmwezi', 'moon');
    await say(ui, page);
    await answerSearch(page);
    await expect.poll(() => withFiles(page), {timeout: 20_000}).toEqual([['zzkali', ['fierce'], 0, false], ['zzmwezi', ['moon'], 0, true]]);
  });

  test('a word with a photo is added, although the dictionary turns out to have it', async ({page}) => {
    const ui = await openPage(page, true);
    await enter(ui, 'zzkali', 'fierce');
    await expect(ui.card).toHaveAttribute('data-status', 'saved');
    await stallSearch(page);
    await enter(ui, 'zzkali', 'fierce');
    await enter(ui, 'zzkali', 'fierce');
    await page.getByTestId('photo-file').setInputFiles({name: 'photo.png', mimeType: 'image/png', buffer: redDot});
    await expect(ui.card.getByRole('img', {name: 'Photo of the word'})).toBeVisible();
    await answerSearch(page);
    await expect(page.getByText('"zzkali" (fierce) is already in the dictionary. This one was added too.')).toBeVisible();
    await expect(page.getByRole('button', {name: 'Add anyway'})).toBeHidden();
    await expect.poll(async () => (await withFiles(page)).sort((a, b) => Number(a[2]) - Number(b[2]))).toEqual([['zzkali', ['fierce'], 0, false], ['zzkali', ['fierce'], 1, false]]);
    await expect(ui.list).toHaveCount(1);
  });

  test('a word whose field is emptied is saved at the next start, although the backend never answered', async ({page}) => {
    const ui = await openPage(page, true);
    await stallSearch(page);
    await ui.word.fill('zzkali');
    await ui.word.press('Enter');
    await expect(ui.card).toContainText('zzkali');
    await ui.word.fill('');
    await page.waitForTimeout(200);
    await page.reload();
    await page.waitForFunction(() => window.__PLAYWRIGHT_UTILS__?.demoApi);
    await expect.poll(() => withFiles(page)).toEqual([['zzkali', [], 0, false]]);
  });

  test('a saved word that is corrected to one that the dictionary has says so', async ({page}) => {
    const ui = await openPage(page, true);
    await enter(ui, 'zzkali', 'fierce');
    await ui.word.fill('zzkal');
    await ui.word.press('Enter');
    await expect(ui.card).toHaveAttribute('data-status', 'saved');
    await ui.word.fill('zzkali');
    await ui.gloss.fill('fierce');
    await ui.gloss.press('Enter');
    await expect(page.getByText('"zzkali" (fierce) is already in the dictionary. This one was added too.')).toBeVisible();
    await expect.poll(() => withFiles(page)).toEqual([['zzkali', ['fierce'], 0, false], ['zzkali', ['fierce'], 0, false]]);
  });

  test('a meaning typed after the page was left and opened again while the backend does not answer', async ({page}) => {
    const ui = await openPage(page, true);
    await stallSearch(page);
    await ui.word.fill('zzkali');
    await ui.word.press('Enter');
    await page.getByRole('button', {name: 'Browse'}).click();
    await page.getByRole('button', {name: 'Add words'}).click();
    await expect(ui.word).toHaveValue('zzkali');
    await ui.gloss.fill('fierce');
    await ui.gloss.press('Enter');
    await answerSearch(page);
    await expect.poll(() => withFiles(page)).toEqual([['zzkali', ['fierce'], 0, false]]);
  });

  test('a lost connection while looking for the word keeps it', async ({page}) => {
    const ui = await openPage(page, true);
    await stallSearch(page);
    await ui.word.fill('zzkali');
    await ui.word.press('Enter');
    await ui.gloss.fill('fierce');
    await ui.gloss.press('Enter');
    await page.evaluate(() => window.dispatchEvent(new Event('fwlite-connection-lost')));
    await expect(ui.card).toHaveAttribute('data-status', 'failed');
    await answerSearch(page); // only a call from before the connection was lost never gets an answer
    await page.evaluate(() => window.dispatchEvent(new Event('fwlite-connection-restored')));
    await expect.poll(() => typed(page)).toEqual([['zzkali', 'fierce']]);
  });
});
