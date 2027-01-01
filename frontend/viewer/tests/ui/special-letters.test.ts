import {expect, test, type Locator, type Page} from '@playwright/test';
import {DemoProjectPage} from './demo-project.page';

const ACUTE = '\u0301';

test.describe('Special letters', () => {
  let projectPage: DemoProjectPage;

  test.beforeEach(async ({page}) => {
    projectPage = new DemoProjectPage(page);
    await projectPage.goto();
    for (const word of ['zŋa', 'zŋu', 'zɓa', 'zɓu', 'zá', 'zká', 'zé', 'zké', 'zí', 'zkí']) {
      await projectPage.api.createEntryWithForms({seh: word});
    }
  });

  const row = (page: Page) => page.getByRole('toolbar', {name: 'Special letters'});
  const letter = (page: Page, name: string) => row(page).getByRole('button', {name, exact: true});
  const setCaret = (input: Locator, start: number, end = start) =>
    input.evaluate((el: HTMLInputElement, [s, e]) => el.setSelectionRange(s, e), [start, end]);

  const otherField = () => projectPage.entryView.lexemeFormField.locator('input').nth(1);

  async function openEntry(headword = 'zŋa'): Promise<Locator> {
    await projectPage.selectEntryByFilter(headword);
    const input = await projectPage.entryView.getLexemeInput();
    await expect(input).toHaveValue(headword);
    await input.click();
    await expect(row(input.page())).toBeVisible();
    return input;
  }

  test('shows the letters of the project for vernacular fields only', async ({page}) => {
    const input = await openEntry();
    await expect(letter(page, 'ɓ')).toBeVisible();
    await expect(letter(page, 'ŋ')).toBeVisible();
    await expect(letter(page, 'Acute accent')).toBeVisible();

    await projectPage.entryView.addSense('gloss');
    const gloss = await projectPage.entryView.getGlossInput();
    await gloss.click();
    await expect(row(page)).toBeHidden();

    // This writing system has hardly any words, so it gets the letters of the others.
    await otherField().click();
    await expect(letter(page, 'ŋ')).toBeVisible();
    await expect(input).not.toBeFocused();
  });

  test('types at the caret, over a selection, as a capital and after a letter, and keeps the focus', async ({page}) => {
    const input = await openEntry();

    await setCaret(input, 1);
    await letter(page, 'ɓ').click();
    await expect(input).toHaveValue('zɓŋa');
    await expect(input).toBeFocused();

    await page.keyboard.type('o');
    await expect(input).toHaveValue('zɓoŋa');
    await letter(page, 'Acute accent').click();
    await expect(input).toHaveValue(`zɓo${ACUTE}ŋa`);

    await setCaret(input, 0, 2);
    await row(page).getByRole('button', {name: 'Capital letter'}).click();
    await letter(page, 'Ŋ').click();
    await expect(input).toHaveValue(`Ŋo${ACUTE}ŋa`);
    await expect(letter(page, 'ŋ')).toBeVisible();
    await expect(input).toBeFocused();
  });

  test('can be undone and is saved', async ({page}) => {
    const input = await openEntry();
    await input.press('End');
    await letter(page, 'ɓ').click();
    await expect(input).toHaveValue('zŋaɓ');
    await input.press('ControlOrMeta+z');
    await expect(input).toHaveValue('zŋa');

    await letter(page, 'ŋ').click();
    await expect(input).toHaveValue('zŋaŋ');
    await input.press('Tab');
    await projectPage.entryView.waitForEntrySaved();
    await expect(projectPage.entryView.container.or(page.locator('body')).getByText('zŋaŋ').first()).toBeVisible();
    const saved = await page.evaluate(async () => {
      const found = await window.__PLAYWRIGHT_UTILS__.demoApi.searchEntries('zŋaŋ');
      return found.map((entry) => entry.lexemeForm.seh);
    });
    expect(saved).toEqual(['zŋaŋ']);
  });

  test('works in rich text: empty field, caret, selection and undo', async ({page}) => {
    await openEntry();
    await projectPage.entryView.addSense('gloss');
    await page.getByRole('button', {name: 'Add Example'}).first().click();
    const sentence = page.getByRole('dialog').locator('[data-field-id="sentence"] .ProseMirror').first();
    const text = () => sentence.evaluate((el) => el.textContent);
    await sentence.click();
    await expect(row(page)).toBeVisible();

    await letter(page, 'ŋ').click();
    await expect.poll(text).toBe('ŋ');
    await expect(sentence).toBeFocused();
    await page.keyboard.type('ab');
    await expect.poll(text).toBe('ŋab');
    await page.keyboard.press('ArrowLeft');
    await letter(page, 'Acute accent').click();
    await expect.poll(text).toBe(`ŋa${ACUTE}b`);

    await page.waitForTimeout(600); // ProseMirror undoes edits less than half a second apart together
    await page.keyboard.press('Shift+ArrowRight');
    await letter(page, 'ɓ').click();
    await expect.poll(text).toBe(`ŋa${ACUTE}ɓ`);
    await page.keyboard.press('ControlOrMeta+z');
    await expect.poll(text).toBe(`ŋa${ACUTE}b`);
  });

  test('works for searching', async ({page}) => {
    const filter = page.getByRole('textbox', {name: 'Search'});
    await filter.focus(); // the app does this itself on start
    await expect(row(page)).toBeHidden();
    await filter.click();
    await letter(page, 'ɓ').click();
    await expect(filter).toHaveValue('ɓ');
    await expect(projectPage.entriesList.entryWithText('zɓa')).toBeVisible();
    await expect(projectPage.entriesList.entryWithText('zŋa')).toHaveCount(0);
  });

  test('works in the new entry dialog without covering its buttons', async ({page}) => {
    await page.getByRole('button', {name: /new (entry|word)/i}).first().click();
    const dialog = page.getByRole('dialog');
    const input = dialog.locator('[data-field-id="lexemeForm"] input').first();
    await expect(input).toBeFocused();
    await letter(page, 'ŋ').click();
    await expect(input).toHaveValue('ŋ');
    await dialog.getByRole('button', {name: /create entry|add word/i}).click({trial: true});
  });

  test('goes away for good for people who type the letters themselves, but not while they type', async ({page}) => {
    const input = await openEntry();
    await input.press('End');
    await input.pressSequentially('ŋɓŋɓŋ');
    await expect(row(page)).toBeVisible();
    await otherField().click();
    await expect(row(page)).toBeHidden();

    await page.goto('/testing/project-view');
    await projectPage.entriesList.entryRows.first().click();
    await (await projectPage.entryView.getLexemeInput()).click();
    await page.waitForTimeout(500);
    await expect(row(page)).toBeHidden();
  });

  test('stays for people who type some of the letters and use the buttons for others', async ({page}) => {
    const input = await openEntry();
    await input.press('End');
    await letter(page, 'Acute accent').click();
    await input.pressSequentially('ŋɓŋɓŋ');
    await otherField().click();
    await page.waitForTimeout(300);
    await expect(row(page)).toBeVisible();
  });

  test('stays for people who type other letters in a word that has special ones', async ({page}) => {
    await projectPage.api.createEntryWithForms({seh: 'zŋɓŋɓ'});
    const input = await openEntry('zŋɓŋɓ');
    await input.press('End');
    await input.pressSequentially('abcdef');
    await otherField().click();
    await page.waitForTimeout(300);
    await expect(row(page)).toBeVisible();
  });

  test('works in the middle of a word that a phone keyboard is composing', async ({page, browserName}) => {
    test.skip(browserName !== 'chromium', 'Only Chromium can be told to compose');
    const input = await openEntry();
    await projectPage.entryView.addSense('gloss');
    await page.getByRole('button', {name: 'Add Example'}).first().click();
    const sentence = page.getByRole('dialog').locator('[data-field-id="sentence"] .ProseMirror').first();
    await sentence.click();
    await page.keyboard.type('x'); // in an empty rich text, composing repeats letters even without the row
    await composeAroundALetter(page);
    await expect.poll(() => sentence.evaluate((el) => el.textContent)).toBe('xkoŋab');
    await page.keyboard.press('Escape');

    await input.fill('');
    await composeAroundALetter(page);
    await expect(input).toHaveValue('koŋab');
    await expect(input).toBeFocused();
  });

  async function composeAroundALetter(page: Page) {
    const keyboard = await page.context().newCDPSession(page);
    const compose = (text: string) =>
      keyboard.send('Input.imeSetComposition', {text, selectionStart: text.length, selectionEnd: text.length});
    await compose('k');
    await compose('ko');
    await letter(page, 'ŋ').click();
    await compose('a');
    await keyboard.send('Input.insertText', {text: 'ab'});
  }

  test('can be used with the keyboard, while the field keeps its cursor', async ({page}) => {
    const input = await openEntry();
    await setCaret(input, 1);
    await input.press('Alt+ArrowDown');
    await expect(row(page).locator('[aria-live]')).toHaveText('ɓ');
    await input.press('ArrowRight');
    await input.press('Enter');
    await expect(input).toHaveValue('zŋŋa');
    await page.keyboard.type('o');
    await expect(input).toHaveValue('zŋoŋa');

    // from the first button to the last ones: hide, capital letter
    await input.press('Alt+ArrowDown');
    await input.press('ArrowLeft');
    await input.press('ArrowLeft');
    await input.press('Enter');
    await input.press('Home');
    await input.press('Enter');
    await expect(input).toHaveValue('zŋoƁŋa');

    // any other key goes on typing
    await input.press('Alt+ArrowDown');
    await page.keyboard.type('u ');
    await expect(input).toHaveValue('zŋoƁu ŋa');
    await expect(input).toBeFocused();
  });

  test('Enter types no letter after a click into the text', async ({page}) => {
    const input = await openEntry();
    await input.click();
    await input.press('Alt+ArrowDown');
    const button = letter(page, 'ɓ');
    await expect(button).toHaveClass(/(^| )border-ring/);
    await input.click();
    await expect(button).not.toHaveClass(/(^| )border-ring/);
    await input.press('Enter');
    await expect(input).toHaveValue('zŋa');
  });

  // Chromium holds timers back after a click or key until the next frame, which a busy device shows late
  test('keeps the letter that was reached with the keyboard when the timers of the click before are late', async ({page}) => {
    await page.evaluate(() => {
      const setTimeout = window.setTimeout.bind(window);
      window.setTimeout = ((run: () => void, delay?: number) => setTimeout(run, delay || 300)) as typeof window.setTimeout;
    });
    const input = await openEntry();
    await input.click();
    await input.press('Alt+ArrowDown');
    await expect(row(page).locator('[aria-live]')).toHaveText('ɓ');
    await page.waitForTimeout(500);
    await input.press('Enter');
    await expect(input).toHaveValue('zŋaɓ');
  });

  test('can be used with the keyboard in a dialog without closing or submitting it', async ({page}) => {
    await page.getByRole('button', {name: /new (entry|word)/i}).first().click();
    const dialog = page.getByRole('dialog');
    const input = dialog.locator('[data-field-id="lexemeForm"] input').first();
    await expect(letter(page, 'ŋ')).toBeVisible();
    await input.press('Alt+ArrowDown');
    await input.press('Escape');
    await page.keyboard.type('a');
    await input.press('Alt+ArrowDown');
    await input.press('Enter');
    await expect(input).toHaveValue('aɓ');
    await expect(dialog).toBeVisible();
  });

  test('does not move or resize a dialog when the focus goes from field to field', async ({page}) => {
    await page.setViewportSize({width: 1280, height: 1300}); // so that the dialog isn't as high as the window
    await page.getByRole('button', {name: /new (entry|word)/i}).first().click();
    const dialog = page.getByRole('dialog');
    await expect(letter(page, 'ŋ')).toBeVisible();
    const gloss = dialog.locator('[data-field-id="gloss"] input').first();
    await dialog.evaluate((el) => Promise.all(el.getAnimations().map((animation) => animation.finished)));
    const place = await gloss.boundingBox();
    await gloss.click();
    await expect(row(page)).toBeHidden();
    expect(await gloss.boundingBox()).toEqual(place);
  });

  test('works for picking an entry', async ({page}) => {
    await openEntry();
    await page.getByRole('button', {name: 'Link a component', exact: true}).click();
    const dialog = page.getByRole('dialog');
    const search = dialog.getByRole('textbox').first();
    await expect(search).toBeFocused();
    await page.waitForTimeout(300);
    await expect(dialog.getByRole('toolbar')).toBeHidden();
    await search.click();
    await dialog.getByRole('button', {name: 'ɓ', exact: true}).click();
    await expect(search).toHaveValue('ɓ');
    await expect(dialog.getByText('zɓa')).toBeVisible();
  });

  test('can be hidden and brought back', async ({page}) => {
    const input = await openEntry();
    await row(page).getByRole('button', {name: 'Hide special letters'}).click();
    await expect(row(page)).toBeHidden();

    await page.getByRole('button', {name: 'View options'}).last().click();
    await page.getByRole('switch', {name: 'Special letters'}).click();
    await page.keyboard.press('Escape');
    await input.click();
    await expect(row(page)).toBeVisible();
  });

  test.describe('on a phone', () => {
    test.use({viewport: {width: 390, height: 520}, hasTouch: true});

    test('is not cut off in the new entry dialog', async ({page}) => {
      await page.getByRole('button', {name: 'New', exact: true}).click();
      await expect(page.getByRole('dialog').locator('[data-field-id="lexemeForm"] input').first()).toBeFocused();
      await expect(letter(page, 'ŋ')).toBeInViewport({ratio: 1});
    });

    test('covers neither the button for a new word nor the field that gets the focus', async ({page}) => {
      await page.getByRole('textbox', {name: 'Search'}).click();
      await expect(row(page)).toBeVisible();
      await page.getByRole('button', {name: 'New', exact: true}).click();

      const field = (id: string) => page.getByRole('dialog').locator(`[data-field-id="${id}"] input`).first();
      await expect(field('lexemeForm')).toBeFocused();
      await expect(row(page)).toBeVisible();
      const lower = page.getByRole('dialog').locator('[data-field-id="lexemeForm"] input').last();
      const bottomOf = async (locator: Locator) => {
        const box = (await locator.boundingBox())!;
        return box.y + box.height;
      };
      const distance = (await bottomOf(lower)) - (await bottomOf(row(page)));
      await page.setViewportSize({width: 390, height: Math.round(520 + distance)});
      await expect
        .poll(async () => Math.abs((await bottomOf(lower)) - (await bottomOf(row(page)))))
        .toBeLessThan(2);

      await lower.focus();
      await expect
        .poll(async () => (await row(page).boundingBox())!.y - (await bottomOf(lower)))
        .toBeGreaterThanOrEqual(0);
    });

    for (const keyboard of [false, true]) test(`scrolls nothing away in a task that slides in${keyboard ? ' together with the keyboard' : ''}`, async ({page}) => {
      await page.setViewportSize({width: 1280, height: 780});
      await page.getByRole('button', {name: 'Tasks'}).first().click();
      await page.locator('[data-field-key]').filter({hasText: 'Example sentence'}).first().click();
      await page.locator('[data-task-id="example-sentence-seh"]').click();
      await page.setViewportSize({width: 390, height: 780});
      if (keyboard) await page.evaluate(() => document.addEventListener('focusin', () => {
        const viewport = window.visualViewport!;
        Object.defineProperty(viewport, 'height', {value: 500, configurable: true});
        for (const type of ['resize', 'scroll', 'scroll']) viewport.dispatchEvent(new Event(type));
      }, {once: true}));
      await projectPage.entriesList.entryRows.first().click();
      const task = page.getByRole('dialog');
      const field = task.locator('[data-field-id="sentence"]').getByRole('textbox');
      const next = task.getByRole('button', {name: 'Next'});

      await expect(field).toBeFocused();
      await expect(letter(page, 'ŋ')).toBeVisible();
      await task.evaluate((dialog) => Promise.all(dialog.getAnimations().map(({finished}) => finished)));
      await expect.poll(async () => (await row(page).boundingBox())!.y).toBeGreaterThan((await field.boundingBox())!.y);
      const {y, height} = (await row(page).boundingBox())!;
      if (keyboard) expect(y + height).toBeLessThanOrEqual(500);
      else expect(y + height).toBeLessThanOrEqual((await next.boundingBox())!.y);
      await expect(task.locator('strong').first()).toBeInViewport({ratio: 1});
      await expect(field).toBeInViewport({ratio: 1});
    });

    async function coverPageLikeAnIphoneKeyboard(page: Page) {
      // Only visualViewport tells
      await page.evaluate(() => {
        Object.defineProperty(window.visualViewport, 'height', {value: 300, configurable: true});
        window.visualViewport!.dispatchEvent(new Event('resize'));
      });
    }

    test('is above the keyboard when picking an entry', async ({page}) => {
      await openEntry();
      await page.getByRole('button', {name: 'Link a component', exact: true}).click();
      const search = page.getByRole('dialog').getByRole('textbox').first();
      await search.click();
      await search.fill('z');
      await expect(letter(page, 'ŋ')).toBeVisible();
      await coverPageLikeAnIphoneKeyboard(page);
      await expect.poll(async () => (await row(page).boundingBox())!.y).toBeLessThan(300);
      await letter(page, 'ŋ').click({position: {x: 5, y: 5}}); // fails if something covers or clips it
      await expect(search).toHaveValue('zŋ');
    });

    test('has buttons for fingers, above the keyboard, and keeps the field in sight', async ({page}) => {
      const input = await openEntry();
      const box = (await letter(page, 'ŋ').boundingBox())!;
      expect(box.width).toBeGreaterThanOrEqual(44);
      expect(box.height).toBeGreaterThanOrEqual(44);

      await coverPageLikeAnIphoneKeyboard(page);
      await expect.poll(async () => (await row(page).boundingBox())!.y + (await row(page).boundingBox())!.height).toBe(300);

      await letter(page, 'ŋ').tap();
      await expect(input).toBeFocused();
      await expect(input).toHaveValue(/ŋ.*ŋ/);
      const field = (await input.boundingBox())!;
      expect(field.y + field.height).toBeLessThanOrEqual((await row(page).boundingBox())!.y);
    });
  });
});
