import {expect, test, type Page} from '@playwright/test';
import {find, openPage, say} from './add-words.page';

const redDot = Buffer.from('iVBORw0KGgoAAAANSUhEUgAAAAoAAAAKCAYAAACNMs+9AAAAFUlEQVR42mP8z8BQz0AEYBxVSF+FABJADveWkH6oAAAAAElFTkSuQmCC', 'base64');

const collected = async (page: Page, prompts: string[]) => (await find(page, ({senses}) => senses.some(({gloss}) => Object.values(gloss).some(text => prompts.includes(text)))))
  .map(({lexemeForm, senses}) => [lexemeForm.seh ?? (lexemeForm['seh-Zxxx-x-audio'] ? 'recording' : undefined), senses[0].gloss] as const)
  .sort((a, b) => JSON.stringify(a).localeCompare(JSON.stringify(b)));

async function openList(page: Page, text: string, hasKeyboard = false) {
  const ui = await openPage(page, hasKeyboard);
  await page.getByRole('button', {name: 'List of meanings'}).click();
  await page.getByLabel('One meaning per line').fill(text);
  await page.getByRole('button', {name: /^Start with/}).click();
  await expect(page.getByRole('dialog')).toBeHidden(); // the fields behind it can be filled, but not by a person
  return {
    ...ui,
    prompt: page.getByTestId('prompt'),
    next: page.getByRole('button', {name: 'Next', exact: true}),
    back: page.getByRole('button', {name: 'Back', exact: true}),
    existing: page.getByTestId('existing-words').getByRole('listitem'),
  };
}

test.describe('on a small phone', () => {
  test.use({viewport: {width: 320, height: 568}});

  test('say a word, press next', async ({page}) => {
    const ui = await openList(page, 'zzwater\nzzmoon');
    await expect(ui.prompt).toHaveText('zzwater');
    await say(ui, page);
    await expect(ui.card).toHaveAttribute('data-status', 'saved', {timeout: 30_000});
    await expect(ui.prompt).toHaveText('zzwater'); // there may be a second word
    await ui.next.click();
    await expect(ui.prompt).toHaveText('zzmoon');
    await expect(ui.card).toBeHidden();
    await say(ui, page);
    await expect(ui.card).toHaveAttribute('data-status', 'saved', {timeout: 30_000});
    await ui.next.click();
    await expect(page.getByLabel('This is the end of the list')).toBeVisible();
    await expect(ui.record).toBeHidden(); // it would have no meaning
    expect(await collected(page, ['zzwater', 'zzmoon'])).toEqual([['recording', {en: 'zzmoon'}], ['recording', {en: 'zzwater'}]]);
  });

  test('the prompt stays while recording', async ({page}) => {
    const ui = await openList(page, 'zzwater\nzzmoon');
    await ui.record.click();
    await expect(ui.stop).toBeVisible();
    await expect(page.locator('[data-testid=prompt-bar][inert]')).toBeVisible();
    await page.waitForTimeout(700);
    await ui.stop.click();
    await expect(page.locator('[data-testid=prompt-bar][inert]')).toBeHidden();
  });

  test('a photo waits for its word until the list comes to it again', async ({page}) => {
    const ui = await openList(page, 'zzwater\nzzmoon');
    await page.getByTestId('photo-file').setInputFiles({name: 'goat.png', mimeType: 'image/png', buffer: redDot});
    await expect(ui.card).toHaveAttribute('data-status', 'saved', {timeout: 30_000});
    await ui.next.click();
    await expect(ui.card).toBeHidden();
    await say(ui, page);
    await ui.next.click();
    await page.getByRole('button', {name: 'Go through the meanings without a word'}).click();
    await expect(ui.prompt).toHaveText('zzwater');
    await expect(ui.card.getByRole('img', {name: 'Photo of the word'})).toBeVisible();
    await say(ui, page);
    await expect(ui.card.getByRole('button', {name: /Play|Pause/})).toBeVisible();
    await expect(ui.card).toHaveAttribute('data-status', 'saved', {timeout: 30_000});
    expect(await collected(page, ['zzwater', 'zzmoon'])).toEqual([['recording', {en: 'zzmoon'}], ['recording', {en: 'zzwater'}]]);
  });

  test('everything is in reach under a long prompt', async ({page}) => {
    const ui = await openList(page, `zz${' to carry something heavy'.repeat(8)}`);
    await say(ui, page);
    for (const button of [ui.next, ui.back, ui.record, page.getByRole('button', {name: 'Close the list of meanings'})]) await expect(button).toBeInViewport({ratio: 1});
    await expect(ui.card.getByRole('button', {name: /Play|Pause/})).toBeInViewport({ratio: 1});
    expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBe(320);
  });

  test('a long line does not push the dialog off the screen', async ({page}) => {
    await openPage(page);
    await page.getByRole('button', {name: 'List of meanings'}).click();
    await page.getByLabel('One meaning per line').fill(`to carry something heavy on the head over a long distance\tporter\nmoon\tlune`);
    await expect(page.getByLabel('Column')).toBeInViewport({ratio: 1});
    await expect(page.getByRole('button', {name: 'Start with 2 meanings'})).toBeInViewport({ratio: 1});
    // Long languages wrap
    const start = page.getByRole('button', {name: 'Start with 2 meanings'});
    await start.getByText('Start with').evaluate(button => (button.textContent = 'Start with 2 meanings '.repeat(2)));
    expect(await page.getByRole('dialog').evaluate(({scrollWidth, clientWidth}) => scrollWidth - clientWidth)).toBe(0);
  });
});

test.describe('an answer stays with the meaning it was given for', () => {
  test('typed text, when the keyboard was hidden before the arrow', async ({page}) => {
    const ui = await openList(page, 'zzwater\nzzmoon');
    const keyboard = page.getByRole('button', {name: 'Type a word'});
    await keyboard.click();
    await expect(ui.word).toBeFocused();
    await ui.word.fill('zza');
    await keyboard.click();
    await expect(ui.word).toBeHidden();
    await ui.next.click();
    await expect(ui.prompt).toHaveText('zzmoon');
    await keyboard.click();
    await expect(ui.word).toBeFocused();
    await expect(ui.word).toHaveValue('');
    await expect.poll(() => collected(page, ['zzwater', 'zzmoon'])).toEqual([['zza', {en: 'zzwater'}]]);
  });

  test('typed text, when another window has moved on in the list', async ({page, context}) => {
    const ui = await openList(page, 'zzwater\nzzmoon', true);
    await ui.word.fill('zza');
    const other = await context.newPage();
    await openPage(other, true);
    await other.getByRole('button', {name: 'Next', exact: true}).click();
    await expect(other.getByTestId('prompt')).toHaveText('zzmoon');
    await page.reload();
    await expect(ui.prompt).toHaveText('zzmoon');
    await expect(ui.word).toHaveValue('');
    await ui.back.click();
    await expect(ui.word).toHaveValue('zza');
  });

  test('typed text, when another window types at the same time', async ({page, context}) => {
    const ui = await openList(page, 'zzwater\nzzmoon', true);
    await ui.word.fill('zza');
    const other = await context.newPage();
    const {word} = await openPage(other, true);
    await expect(other.getByTestId('prompt')).toHaveText('zzwater');
    await expect(word).toHaveValue('');
    await word.fill('zzb');
    await ui.next.click();
    await expect.poll(() => collected(page, ['zzwater', 'zzmoon'])).toEqual([['zza', {en: 'zzwater'}]]);
    await other.getByRole('button', {name: 'Next', exact: true}).click();
    await expect.poll(() => collected(other, ['zzwater', 'zzmoon'])).toEqual([['zzb', {en: 'zzwater'}]]);
  });

  test('a photo that takes long to prepare', async ({page}) => {
    const ui = await openList(page, 'zzwater\nzzmoon');
    await page.evaluate(() => {
      window.createImageBitmap = async () => {
        await new Promise(resolve => setTimeout(resolve, 1500));
        const canvas = new OffscreenCanvas(20, 20);
        canvas.getContext('2d')!.fillRect(0, 0, 20, 20);
        return canvas.transferToImageBitmap();
      };
    });
    // Not a type that can be saved as it is
    await page.getByTestId('photo-file').setInputFiles({name: 'photo.heic', mimeType: 'image/heic', buffer: Buffer.from('photo')});
    await ui.next.click();
    await expect(ui.prompt).toHaveText('zzmoon');
    await expect.poll(() => collected(page, ['zzwater', 'zzmoon'])).toEqual([[undefined, {en: 'zzwater'}]]);
  });

  test('a list that takes long to start stays in front', async ({page}) => {
    await openPage(page);
    await page.evaluate(() => {
      const {demoApi} = window.__PLAYWRIGHT_UTILS__;
      const outlines = demoApi.getEntryOutlines.bind(demoApi);
      demoApi.getEntryOutlines = async (...args) => { await new Promise(resolve => setTimeout(resolve, 2000)); return outlines(...args); };
    });
    await page.getByRole('button', {name: 'List of meanings'}).click();
    await page.getByLabel('One meaning per line').fill('father\nzzmoon');
    await page.getByRole('button', {name: 'Start with 2 meanings'}).click();
    await page.keyboard.press('Escape');
    await expect(page.getByTestId('prompt')).toHaveText('father');
    await expect(page.getByRole('dialog')).toBeVisible();
    await expect(page.getByRole('dialog')).toBeHidden();
    await expect(page.getByTestId('prompt')).toHaveText('zzmoon');
  });
});

test.describe('on a computer', () => {
  test('word, Enter, Enter', async ({page}) => {
    const ui = await openList(page, 'zzwater\nzzmoon\nzzsun', true);
    await expect(ui.word).toBeFocused();
    await page.keyboard.press('Enter'); // nothing to go on from
    await expect(ui.prompt).toHaveText('zzwater');
    for (const [word, next] of [['zza', 'zzmoon'], ['zzb', 'zzsun']]) {
      await page.keyboard.type(word);
      await page.keyboard.press('Enter');
      await expect(ui.word).toHaveValue('');
      await expect(ui.card).toBeVisible();
      await page.keyboard.press('Enter');
      await expect(ui.prompt).toHaveText(next);
      await expect(ui.word).toBeFocused();
    }
    await expect.poll(() => collected(page, ['zzwater', 'zzmoon', 'zzsun'])).toEqual([['zza', {en: 'zzwater'}], ['zzb', {en: 'zzmoon'}]]);
  });

  for (const button of ['Next', 'Close the list of meanings']) {
    test(`text without Enter is saved with its own prompt: ${button}`, async ({page}) => {
      const ui = await openList(page, 'zzwater\nzzmoon', true);
      // The answer comes after the prompt has changed
      await page.evaluate(() => {
        const {demoApi} = window.__PLAYWRIGHT_UTILS__;
        const search = demoApi.searchEntries.bind(demoApi);
        demoApi.searchEntries = async (...args) => { await new Promise(resolve => setTimeout(resolve, 1000)); return search(...args); };
      });
      await ui.word.fill('zza');
      await page.getByRole('button', {name: button, exact: true}).click();
      if (button === 'Next') await expect(ui.prompt).toHaveText('zzmoon');
      else await expect(ui.gloss).toBeVisible();
      await expect(ui.word).toHaveValue('');
      await expect.poll(() => collected(page, ['zzwater', 'zzmoon'])).toEqual([['zza', {en: 'zzwater'}]]);
      await expect(ui.card).toBeHidden();
    });
  }

  test('the same word for the same prompt is not added twice', async ({page}) => {
    const ui = await openList(page, 'zzwater', true);
    for (let i = 0; i < 2; i++) {
      await ui.word.fill('zza');
      await ui.word.press('Enter');
    }
    await expect(page.getByText('"zza" (zzwater) is already in the dictionary.')).toBeVisible();
    expect(await collected(page, ['zzwater'])).toHaveLength(1);
    await page.getByRole('button', {name: 'Add anyway'}).click();
    await expect.poll(() => collected(page, ['zzwater'])).toEqual([['zza', {en: 'zzwater'}], ['zza', {en: 'zzwater'}]]);
  });

  test('a prompt that has a word is passed over, and shows it', async ({page}) => {
    const ui = await openList(page, 'father\nzzmoon', true);
    await expect(ui.prompt).toHaveText('zzmoon');
    await expect(ui.existing).toHaveCount(0);
    await ui.back.click();
    await expect(ui.prompt).toHaveText('father');
    await expect(ui.existing.first()).toBeVisible();
  });

  test('the list and the place in it are there after a restart, also the closed one', async ({page}) => {
    const ui = await openList(page, 'zzwater\nzzmoon\nzzsun', true);
    await ui.next.click();
    await expect(ui.prompt).toHaveText('zzmoon');
    await page.reload();
    await expect(ui.prompt).toHaveText('zzmoon');
    await page.getByRole('button', {name: 'Close the list of meanings'}).click();
    await expect(ui.gloss).toBeVisible();
    await page.reload();
    await expect(ui.gloss).toBeVisible();
    await page.getByRole('button', {name: 'List of meanings'}).click();
    await expect(ui.prompt).toHaveText('zzmoon');
  });

  test('skipped prompts come again from the end', async ({page}) => {
    const ui = await openList(page, 'zzwater\nzzmoon', true);
    await ui.next.click();
    await ui.next.click();
    await page.getByRole('button', {name: 'Go through the meanings without a word'}).click();
    await expect(ui.prompt).toHaveText('zzwater');
  });

  test('a file with several languages', async ({page}) => {
    const ui = await openPage(page, true);
    const languages = await page.evaluate(async () => (await window.__PLAYWRIGHT_UTILS__.demoApi.getWritingSystems()).analysis.filter(ws => !ws.isAudio).map(({wsId, name}) => ({wsId, name})));
    const other = languages[1];
    await page.getByRole('button', {name: 'List of meanings'}).click();
    const file = page.getByTestId('word-list-file');
    await file.setInputFiles({name: 'list.xlsx', mimeType: 'application/octet-stream', buffer: Buffer.from([0x50, 0x4B, 3, 4, 0, 0])});
    await expect(page.getByRole('alert')).toContainText("This file can't be read");
    await file.setInputFiles({name: 'list.csv', mimeType: 'text/csv', buffer: Buffer.from(`No;Other;${other.name}\r\n1;zzwater;"zzágua; doce"\r\n2;zzmoon;zzlua\r\n`, 'latin1')});
    await expect(page.getByRole('alert')).toBeHidden();
    await expect(page.getByLabel('Column')).toContainText('zzágua; doce · zzlua');
    await expect(page.getByLabel('Language of the list')).toContainText(other.name);
    await page.getByRole('button', {name: 'Start with 2 meanings'}).click();
    await expect(page.getByRole('dialog')).toBeHidden();
    await ui.word.fill('zza');
    await ui.word.press('Enter');
    await expect.poll(() => collected(page, ['zzágua; doce'])).toEqual([['zza', {[other.wsId]: 'zzágua; doce'}]]);
  });
});
