import {expect, test, type Page} from '@playwright/test';

const theirs = 'theirs: where people live';

async function openWord(page: Page, meanings = 1) {
  await page.goto('/testing/project-view/tasks?taskId=sense-no-definition-en');
  await page.waitForFunction(() => window.__PLAYWRIGHT_UTILS__?.demoApi);
  const id = await page.evaluate(async (meanings) => {
    const api = window.__PLAYWRIGHT_UTILS__.demoApi;
    const id = crypto.randomUUID();
    await api.createEntry({
      id, lexemeForm: {seh: '!!elsewhere'}, citationForm: {}, note: {}, literalMeaning: {},
      senses: Array.from({length: meanings}, () => (
        {id: crypto.randomUUID(), entryId: id, gloss: {en: 'house'}, definition: {}, semanticDomains: [], exampleSentences: [], pictures: []}
      )),
      components: [], complexForms: [], complexFormTypes: [], variantOf: [], variants: [], publishIn: [],
    } as unknown as Parameters<typeof api.createEntry>[0], {includeComplexFormsAndComponents: true, autoAddMainPublication: false});
    return id;
  }, meanings);
  await page.getByRole('row', {name: /elsewhere/}).click();
  const dialog = page.getByRole('dialog');
  const field = dialog.locator('[data-field-id="definition"]').getByRole('textbox').first();
  await expect(field).toBeFocused();
  await expect(field).toHaveText('');

  async function current(meaning = 0) {
    return page.evaluate(async ({id, meaning}) => {
      const {gloss, definition} = (await window.__PLAYWRIGHT_UTILS__.demoApi.getEntry(id))!.senses[meaning];
      return {gloss: gloss.en, definition: definition.en?.spans.map(({text}) => text).join('')};
    }, {id, meaning});
  }
  async function writeElsewhere(change: {definition?: string, gloss?: string}, meaning = 0) {
    await page.evaluate(async ({id, change, meaning}) => {
      const api = window.__PLAYWRIGHT_UTILS__.demoApi;
      const before = (await api.getEntry(id))!;
      const after = structuredClone(before);
      if (change.gloss) after.senses[meaning].gloss.en = change.gloss;
      if (change.definition) after.senses[meaning].definition.en = {spans: [{text: change.definition, ws: 'en'}]};
      await api.updateEntry(before, after);
    }, {id, change, meaning});
    await page.waitForTimeout(500); // the drawer hears of it a moment later
  }
  return {dialog, field, current, writeElsewhere};
}

test('a text that somebody else writes meanwhile shows up in the open word of a task', async ({page}) => {
  const {dialog, field, current, writeElsewhere} = await openWord(page);
  await writeElsewhere({definition: theirs});
  await expect(field).toHaveText(theirs);
  await dialog.getByRole('button', {name: 'Next'}).click();
  await expect(dialog.getByText('!!elsewhere')).toBeHidden();
  expect(await current()).toEqual({gloss: 'house', definition: theirs});
});

test('a text typed in a task does not replace one that somebody else wrote meanwhile', async ({page}) => {
  const {dialog, field, current, writeElsewhere} = await openWord(page);
  await field.pressSequentially('my own ');
  await writeElsewhere({definition: theirs});
  await expect(field).toHaveText('my own');
  await field.pressSequentially('text');
  await dialog.getByRole('button', {name: 'Next'}).click();
  await expect(dialog.getByText('!!elsewhere')).toBeHidden();
  expect(await current()).toEqual({gloss: 'house', definition: theirs});
  await expect(dialog.getByText(/^0 of \d+ done$/)).toBeVisible();
  // to copy it
  await expect(page.getByText('were not saved')).toBeVisible();
  await expect(page.getByText('my own text')).toBeVisible();
});

test('a text typed in a task is saved beside what somebody else changed in another field', async ({page}) => {
  const {dialog, field, current, writeElsewhere} = await openWord(page);
  await field.pressSequentially('my own ');
  await writeElsewhere({gloss: 'home'});
  await field.pressSequentially('text');
  await dialog.getByRole('button', {name: 'Next'}).click();
  await expect(dialog.getByText('!!elsewhere')).toBeHidden();
  await expect.poll(() => current()).toEqual({gloss: 'home', definition: 'my own text'});
  await expect(dialog.getByText(/^1 of \d+ done$/)).toBeVisible();
});

test('a text that was not saved because of somebody else is not saved the next time either', async ({page}) => {
  const {dialog, field, current, writeElsewhere} = await openWord(page);
  await field.pressSequentially('my own ');
  await writeElsewhere({definition: theirs});
  // as when a phone locks
  await page.evaluate(() => window.dispatchEvent(new Event('pagehide')));
  await expect(page.getByText('were not saved')).toBeVisible();
  await expect(field).toHaveText(theirs);
  await dialog.getByRole('button', {name: 'Next'}).press('Enter'); // the message can cover it
  await expect(dialog.getByText('!!elsewhere')).toBeHidden();
  expect(await current()).toEqual({gloss: 'house', definition: theirs});
});

test('a text that somebody else writes in the next meaning of the open word shows up there', async ({page}) => {
  const {dialog, field, current, writeElsewhere} = await openWord(page, 2);
  await writeElsewhere({definition: theirs, gloss: 'home'}, 1);
  await field.pressSequentially('my own');
  await dialog.getByRole('button', {name: 'Next'}).click();
  await expect(field).toHaveText(theirs);
  await field.press('End');
  await field.pressSequentially(' and I');
  await dialog.getByRole('button', {name: 'Next'}).click();
  await expect(dialog.getByText('!!elsewhere')).toBeHidden();
  await expect.poll(() => current(0)).toEqual({gloss: 'house', definition: 'my own'});
  await expect.poll(() => current(1)).toEqual({gloss: 'home', definition: `${theirs} and I`});
});

test('an answer from before the own text was saved does not make the next one get lost', async ({page}) => {
  const {field, current} = await openWord(page);
  await field.pressSequentially('mine');
  await page.evaluate(async () => {
    const api = window.__PLAYWRIGHT_UTILS__.demoApi;
    const getEntry = api.getEntry.bind(api);
    const word = (await api.getEntries()).find(({lexemeForm}) => lexemeForm.seh === '!!elsewhere')!;
    const [before, after] = [(await getEntry(word.id))!, (await getEntry(word.id))!];
    after.senses[0].gloss.en = 'home';
    const held: (() => void)[] = [];
    api.getEntry = async (id) => {
      const entry = await getEntry(id);
      await new Promise<void>(resolve => held.push(resolve));
      return entry;
    };
    Object.assign(window, {held, answer: () => {
      api.getEntry = getEntry;
      held.forEach(resolve => resolve());
    }});
    void api.updateEntry(before, after);
  });
  await page.waitForFunction(() => (window as unknown as {held: unknown[]}).held.length > 0);
  await page.evaluate(() => window.dispatchEvent(new Event('pagehide')));
  await expect.poll(() => page.evaluate(() => Object.keys(sessionStorage).some(key => key.startsWith('unsaved-')))).toBe(false);
  await page.evaluate(() => (window as unknown as {answer: () => void}).answer());
  await field.pressSequentially(' and more');
  await page.keyboard.press('Escape');
  await expect(page.getByRole('dialog')).toBeHidden();
  await expect.poll(async () => (await current()).definition).toBe('mine and more');
});

test('a text that is refused because of somebody else is not called "not saved yet" first', async ({page}) => {
  const {dialog, field, writeElsewhere} = await openWord(page, 2);
  await field.pressSequentially('my own text');
  await writeElsewhere({definition: theirs});
  await page.evaluate(() => {
    const api = window.__PLAYWRIGHT_UTILS__.demoApi;
    const getEntry = api.getEntry.bind(api);
    api.getEntry = async (id) => {
      await new Promise(resolve => setTimeout(resolve, 500));
      return getEntry(id);
    };
    const seen: string[] = [];
    Object.assign(window, {seen});
    new MutationObserver(() => {
      if (document.body.textContent?.includes('Not saved yet')) seen.push('Not saved yet');
    }).observe(document.body, {childList: true, subtree: true});
  });
  await dialog.getByRole('button', {name: 'Next'}).click();
  await expect(page.getByText('were not saved')).toBeVisible();
  await expect(page.getByText('my own text')).toBeVisible();
  expect(await page.evaluate(() => (window as unknown as {seen: string[]}).seen)).toEqual([]);
});

test('a text typed in a task for a word that was merged meanwhile is shown, with the name of the other word', async ({page}) => {
  const {dialog, field} = await openWord(page);
  await field.pressSequentially('my own text');
  await page.evaluate(async () => {
    const api = window.__PLAYWRIGHT_UTILS__.demoApi;
    const source = (await api.searchEntries('!!elsewhere'))[0];
    const id = crypto.randomUUID();
    const target = await api.createEntry({...source, id, lexemeForm: {seh: '!!remaining'}, senses: []},
      {includeComplexFormsAndComponents: true, autoAddMainPublication: false});
    await api.mergeEntries(source, target, {...target, senses: source.senses}, {});
  });
  await dialog.getByRole('button', {name: 'Next'}).click();
  await expect(page.getByText('"!!elsewhere" was merged into "!!remaining" while you were changing it')).toBeVisible();
  await expect(page.getByText('my own text')).toBeVisible();
  await expect(page.locator('[data-sonner-toast]')).toHaveCount(1);
  await expect(dialog.getByText(/^0 of \d+ done$/)).toBeVisible();
  await page.keyboard.press('Escape');
  await expect(dialog).toBeHidden();
  await page.getByRole('button', {name: 'Done'}).click();
  await expect(page.getByRole('heading', {name: 'All tasks'})).toBeVisible();
});

test('the review of a task says which meaning each row is about', async ({page}) => {
  const {dialog, field} = await openWord(page, 2);
  await field.pressSequentially('first');
  await dialog.getByRole('button', {name: 'Next'}).click();
  await expect(field).toHaveText('');
  await field.pressSequentially('second');
  await dialog.getByRole('button', {name: 'Next'}).click();
  await expect(dialog.getByText('!!elsewhere')).toBeHidden();
  await page.keyboard.press('Escape');
  await expect(dialog).toBeHidden();
  await page.getByRole('button', {name: 'Done'}).click();
  await page.getByRole('button', {name: 'Review what you filled in'}).click();
  await expect(page.getByRole('row')).toHaveText([/!!elsewhere.*house.*first/s, /!!elsewhere.*house.*second/s]);
});
