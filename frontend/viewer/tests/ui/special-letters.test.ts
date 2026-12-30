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
    await projectPage.entryView.lexemeFormField.locator('input').nth(1).click();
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
    const filter = page.getByRole('textbox', {name: 'Filter'});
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

  test('goes away for good for people who type the letters themselves', async ({page}) => {
    const input = await openEntry();
    await input.press('End');
    await input.pressSequentially('ŋ');
    await expect(row(page)).toBeVisible();
    await input.pressSequentially('ɓ');
    await expect(row(page)).toBeHidden();

    await page.reload();
    await projectPage.waitFor();
    await projectPage.entriesList.entryRows.first().click();
    await (await projectPage.entryView.getLexemeInput()).click();
    await page.waitForTimeout(500);
    await expect(row(page)).toBeHidden();
  });

  test('can be hidden and brought back', async ({page}) => {
    const input = await openEntry();
    await row(page).getByRole('button', {name: 'Hide special letters'}).click();
    await expect(row(page)).toBeHidden();

    await page.getByRole('button', {name: 'View options'}).click();
    await page.getByRole('switch', {name: 'Special letters'}).click();
    await page.keyboard.press('Escape');
    await input.click();
    await expect(row(page)).toBeVisible();
  });

  test.describe('on a phone', () => {
    test.use({viewport: {width: 390, height: 700}, hasTouch: true});

    test('has buttons for fingers, above the keyboard, and keeps the field in sight', async ({page}) => {
      const input = await openEntry();
      const box = (await letter(page, 'ŋ').boundingBox())!;
      expect(box.width).toBeGreaterThanOrEqual(44);
      expect(box.height).toBeGreaterThanOrEqual(44);

      // An iPhone keyboard covers the page: only visualViewport tells.
      await page.evaluate(() => {
        Object.defineProperty(window.visualViewport, 'height', {value: 380, configurable: true});
        window.visualViewport!.dispatchEvent(new Event('resize'));
      });
      await expect.poll(async () => (await row(page).boundingBox())!.y + (await row(page).boundingBox())!.height).toBe(380);

      await letter(page, 'ŋ').tap();
      await expect(input).toBeFocused();
      await expect(input).toHaveValue(/ŋ.*ŋ/);
      const field = (await input.boundingBox())!;
      expect(field.y + field.height).toBeLessThanOrEqual((await row(page).boundingBox())!.y);
    });
  });
});
