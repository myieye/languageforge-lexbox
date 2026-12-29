import {expect, test, type Page} from '@playwright/test';
import type {IEntry} from '$lib/dotnet-types';
import {DemoProjectPage} from './demo-project.page';

const phone = {width: 390, height: 780};
const redDot = Buffer.from('iVBORw0KGgoAAAANSUhEUgAAAAoAAAAKCAYAAACNMs+9AAAAFUlEQVR42mP8z8BQz0AEYBxVSF+FABJADveWkH6oAAAAAElFTkSuQmCC', 'base64');

/** A microphone that hums, because the test browsers have none */
async function openPage(page: Page, hasKeyboard = false) {
  await page.addInitScript(() => {
    navigator.mediaDevices.getUserMedia = () => {
      const context = new AudioContext();
      const tone = context.createOscillator();
      const output = context.createMediaStreamDestination();
      tone.connect(output);
      tone.start();
      return Promise.resolve(output.stream);
    };
  });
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

async function say(ui: Awaited<ReturnType<typeof openPage>>, page: Page) {
  await ui.record.click();
  await expect(ui.stop).toBeVisible();
  await page.waitForTimeout(700); // the length of a word
  await ui.stop.click();
  await expect(ui.record).toBeVisible();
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
    await ui.record.click();
    await expect(ui.stop).toBeVisible();
    await page.waitForTimeout(700);
    await page.evaluate(() => {
      Object.defineProperty(document, 'hidden', {value: true});
      document.dispatchEvent(new Event('visibilitychange'));
    });
    await expect(ui.card).toHaveAttribute('data-status', 'saved', {timeout: 30_000});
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

  test('half-typed text is still there after a reload', async ({page}) => {
    const ui = await openPage(page, true);
    await ui.word.fill('zzha');
    await page.reload();
    await expect(ui.word).toHaveValue('zzha');
  });
});
