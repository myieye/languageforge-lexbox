import {expect, test, type Page} from '@playwright/test';

import type {ICreateEntryOptions, IEntry} from '$lib/dotnet-types';
import type {IHistoryServiceJsInvokable} from '$lib/dotnet-types/generated-types/FwLiteShared/Services/IHistoryServiceJsInvokable';
import {DemoProjectPage} from './demo-project.page';

test.describe('An entry changed elsewhere while typing in it', () => {
  let projectPage: DemoProjectPage;
  let entryId: string;
  let headword: string;

  test.beforeEach(async ({page}) => {
    projectPage = new DemoProjectPage(page);
    await projectPage.goto();
    ({entryId, headword} = await projectPage.api.getEntryWithEnglishGloss());
    await projectPage.selectEntryByFilter(headword);
  });

  function changeElsewhere(page: Page, change: {gloss?: string; definition?: string; lexeme?: string}) {
    return page.evaluate(async ({id, change}) => {
      const api = window.__PLAYWRIGHT_UTILS__.demoApi;
      const before = (await api.getEntry(id))!;
      const after: IEntry = structuredClone(before);
      if (change.gloss !== undefined) after.senses[0].gloss.en = change.gloss;
      if (change.definition !== undefined) after.senses[0].definition.en = {spans: [{text: change.definition, ws: 'en'}]};
      if (change.lexeme !== undefined) after.lexemeForm.seh = change.lexeme;
      await api.updateEntry(before, after);
    }, {id: entryId, change});
  }

  function deleteElsewhere(page: Page) {
    return page.evaluate((id) => {
      const api = window.__PLAYWRIGHT_UTILS__.demoApi;
      // The demo doesn't answer like the backend here
      api.getEntry = () => Promise.resolve(undefined as unknown as IEntry);
      api.updateEntry = () => Promise.reject(new Error('Simulated not found'));
      return api.deleteEntry(id);
    }, entryId);
  }

  test('the typed text stays, and the replaced one is shown to copy below the field', async ({page, context, browserName}) => {
    if (browserName === 'chromium') await context.grantPermissions(['clipboard-read', 'clipboard-write']);
    const gloss = await projectPage.entryView.getGlossInput(0, 'Eng');
    await gloss.click();
    await gloss.fill('mine');
    // Screen readers announce a change in a status, but often not a new one
    const statuses = await page.locator('[role="status"]').count();
    await changeElsewhere(page, {gloss: 'theirs'});

    const note = page.getByRole('status').filter({hasText: 'Your text replaces "theirs"'});
    await expect(note).toBeVisible();
    await expect(page.locator('[role="status"]')).toHaveCount(statuses);
    await expect(gloss).toBeFocused();
    await page.keyboard.type('!');
    await expect(gloss).toHaveValue('mine!');

    await note.getByRole('button', {name: 'Copy'}).click(); // leaves the field
    if (browserName === 'chromium') expect(await page.evaluate(() => navigator.clipboard.readText())).toBe('theirs');
    await expect.poll(() => projectPage.api.getEntryGloss(entryId, 'en')).toBe('mine!');
    await expect(note).toBeVisible();

    await gloss.fill('theirs');
    await expect(note).toBeHidden();
  });

  test('a change that arrives after leaving the field, before the save, is kept or named', async ({page}) => {
    const gloss = await projectPage.entryView.getGlossInput(0, 'Eng');
    await gloss.fill('mine');
    // Somebody else's save is stored while this one is on its way
    await page.evaluate((id) => {
      const api = window.__PLAYWRIGHT_UTILS__.demoApi;
      const [update, updateIfUnchanged] = [api.updateEntry.bind(api), api.updateEntryIfUnchanged.bind(api)];
      let theirs: Promise<IEntry> | undefined;
      const saveTheirs = () => theirs ??= (async () => {
        const before = (await api.getEntry(id))!;
        const after: IEntry = structuredClone(before);
        after.senses[0].gloss.en = 'theirs';
        return update(before, after);
      })();
      api.updateEntry = async (before, after) => (await saveTheirs(), update(before, after));
      api.updateEntryIfUnchanged = async (before, after) => (await saveTheirs(), updateIfUnchanged(before, after));
    }, entryId);
    await gloss.blur();

    const storedOrShown = async () => [await projectPage.api.getEntryGloss(entryId, 'en'), await page.locator('body').innerText()].join(' ');
    await expect.poll(storedOrShown).toContain('mine');
    await expect.poll(storedOrShown).toContain('theirs');
  });

  /** Somebody else's change is stored between the next save and what it began with, and the page doesn't know */
  function changeJustBeforeTheSave(page: Page, change: {gloss?: string; definition?: string; example?: string}) {
    return page.evaluate(({id, change}) => {
      const api = window.__PLAYWRIGHT_UTILS__.demoApi;
      const save = api.updateEntryOverNewer.bind(api);
      api.updateEntryOverNewer = async (before, after) => {
        api.updateEntryOverNewer = save;
        const current = (await api.getEntry(id))!;
        const theirs: IEntry = structuredClone(current);
        const [sense] = theirs.senses;
        const rich = (text: string, ws = 'en') => ({spans: [{text, ws}]});
        if (change.gloss !== undefined) sense.gloss.en = change.gloss;
        if (change.definition !== undefined) sense.definition.en = rich(change.definition);
        if (change.example) sense.exampleSentences.push({...sense.exampleSentences[0], id: crypto.randomUUID(), sentence: {seh: rich(change.example, 'seh')}});
        await api.updateEntry(current, theirs);
        return save(before, after);
      };
    }, {id: entryId, change});
  }
  /** The save is answered on the event "answer" */
  function holdTheAnswer(page: Page) {
    return page.evaluate(() => {
      const api = window.__PLAYWRIGHT_UTILS__.demoApi;
      const save = api.updateEntryOverNewer;
      api.updateEntryOverNewer = async (before, after) => {
        const result = await save(before, after);
        await new Promise((resolve) => window.addEventListener('answer', resolve, {once: true}));
        return result;
      };
    });
  }
  const notes = (page: Page) => page.getByRole('status').filter({hasText: 'somewhere else'});
  const toasts = (page: Page) => page.locator('[data-sonner-toast]');

  test('what only the save found is shown below the field, and stays there', async ({page, context, browserName}) => {
    if (browserName === 'chromium') await context.grantPermissions(['clipboard-read', 'clipboard-write']);
    const gloss = await projectPage.entryView.getGlossInput(0, 'Eng');
    await changeJustBeforeTheSave(page, {gloss: 'theirs'});
    await gloss.fill('mine');
    await gloss.blur();
    await expect(notes(page)).toContainText('Your text replaces "theirs"');
    await expect.poll(() => projectPage.api.getEntryGloss(entryId, 'en')).toBe('mine');
    await changeElsewhere(page, {lexeme: 'changed-lexeme'});
    await expect(await projectPage.entryView.getLexemeInput()).toHaveValue('changed-lexeme');
    await expect(gloss).toHaveValue('mine');
    await expect(notes(page)).toHaveCount(1);
    await expect(toasts(page)).toHaveCount(0);
    await notes(page).getByRole('button', {name: 'Copy'}).click();
    if (browserName === 'chromium') expect(await page.evaluate(() => navigator.clipboard.readText())).toBe('theirs');

    await page.clock.setFixedTime(Date.now() + 6000); // there was time to read it
    await gloss.fill('mine again');
    await expect(notes(page)).toHaveCount(0);
  });

  test('typing on after Enter does not take away what the save found', async ({page}) => {
    const gloss = await projectPage.entryView.getGlossInput(0, 'Eng');
    await changeJustBeforeTheSave(page, {gloss: 'theirs'});
    await gloss.fill('mine');
    await gloss.press('Enter');
    await expect(notes(page)).toContainText('theirs');
    await page.keyboard.type('!');
    await expect(gloss).toHaveValue('mine!');
    await expect(notes(page)).toContainText('theirs');

    // Loads the word with "mine" while "mine!" isn't saved yet, as a slow page also does after its own save
    await changeElsewhere(page, {lexeme: 'changed-lexeme'});
    await expect(await projectPage.entryView.getLexemeInput()).toHaveValue('changed-lexeme');
    await expect(gloss).toHaveValue('mine!');
    await expect(notes(page)).toContainText('theirs');
  });

  test('what the save found stays until the field is entered again', async ({page}) => {
    const gloss = await projectPage.entryView.getGlossInput(0, 'Eng');
    await changeJustBeforeTheSave(page, {gloss: 'theirs'});
    await gloss.fill('mine');
    await gloss.press('Enter');
    await expect(notes(page)).toContainText('theirs');
    await page.clock.setFixedTime(Date.now() + 60_000); // e.g. looking at something else
    await page.keyboard.type('!');
    await expect(gloss).toHaveValue('mine!');
    await expect(notes(page)).toContainText('theirs');

    await gloss.blur();
    await expect.poll(() => projectPage.api.getEntryGloss(entryId, 'en')).toBe('mine!');
    await expect(notes(page)).toContainText('theirs');
    await gloss.click();
    await page.keyboard.type('?');
    await expect(notes(page)).toHaveCount(0);
  });

  test('it is shown only below the language that it was typed in', async ({page}) => {
    await changeJustBeforeTheSave(page, {gloss: 'theirs'});
    await (await projectPage.entryView.getGlossInput(0, 'Eng')).fill('mine');
    const other = await projectPage.entryView.getGlossInput(0, 'Por');
    await other.click();
    await page.keyboard.type('goes on');
    await expect(notes(page)).toContainText('theirs');
    await expect(notes(page)).toHaveCount(1);
    await expect(other).toBeFocused();
  });

  test('what only the save found is shown for formatted text', async ({page}) => {
    await changeJustBeforeTheSave(page, {definition: 'their definition'});
    await page.locator('[data-field-id="definition"] [contenteditable="true"]').first().click();
    await page.keyboard.type('mine');
    await page.locator('[data-field-id="definition"] [contenteditable="true"]').first().blur();
    await expect(notes(page)).toContainText('Your text replaces "their definition"');
    await expect(toasts(page)).toHaveCount(0);

    await page.clock.setFixedTime(Date.now() + 6000);
    await page.locator('[data-field-id="definition"] [contenteditable="true"]').first().click();
    await page.keyboard.type('!');
    await expect(notes(page)).toHaveCount(0);
  });

  test('nothing is said when both wrote the same', async ({page}) => {
    await changeJustBeforeTheSave(page, {gloss: 'the same'});
    const gloss = await projectPage.entryView.getGlossInput(0, 'Eng');
    await gloss.fill('the same');
    await gloss.blur();
    await expect.poll(() => projectPage.api.getEntryGloss(entryId, 'en')).toBe('the same');
    await changeElsewhere(page, {lexeme: 'changed-lexeme'}); // shown once everything is saved
    await expect(await projectPage.entryView.getLexemeInput()).toHaveValue('changed-lexeme');
    await expect(notes(page)).toHaveCount(0);
    await expect(toasts(page)).toHaveCount(0);
  });

  test('a message has the text when another word was opened meanwhile', async ({page}) => {
    const other = await projectPage.api.createEntryWithHeadword('another-word');
    await changeJustBeforeTheSave(page, {gloss: 'theirs'});
    await (await projectPage.entryView.getGlossInput(0, 'Eng')).fill('mine');
    await holdTheAnswer(page);
    await projectPage.selectEntryByFilter(other.headword);
    await expect(await projectPage.entryView.getLexemeInput()).toHaveValue(other.headword);
    await page.evaluate(() => window.dispatchEvent(new Event('answer')));
    await expect(toasts(page)).toContainText('replaced something that was changed somewhere else');
    await expect(toasts(page)).toContainText('theirs');
    await expect(notes(page)).toHaveCount(0);
  });

  test('a message has the text when the word is left before anybody could read the note', async ({page}) => {
    await changeJustBeforeTheSave(page, {gloss: 'theirs'});
    const gloss = await projectPage.entryView.getGlossInput(0, 'Eng');
    await gloss.fill('mine');
    await gloss.blur();
    await expect(notes(page)).toContainText('Your text replaces "theirs"');
    await page.getByRole('button', {name: 'Dashboard'}).click();
    await expect(toasts(page)).toContainText('theirs');
  });

  for (const {field, change, type} of [
    {field: 'plain', change: {gloss: ''}, type: async () => (await projectPage.entryView.getGlossInput(0, 'Eng')).fill('mine')},
    {field: 'formatted', change: {definition: ''}, type: async (page: Page) => {
      await page.locator('[data-field-id="definition"] [contenteditable="true"]').first().click();
      await page.keyboard.press('ControlOrMeta+a');
      await page.keyboard.type('mine');
    }},
  ]) {
    test(`a message says that a ${field} text was cleared when another word is open before the save is answered`, async ({page}) => {
      const other = await projectPage.api.createEntryWithHeadword('another-word');
      await changeJustBeforeTheSave(page, change);
      await type(page);
      await holdTheAnswer(page);
      await projectPage.selectEntryByFilter(other.headword);
      await expect(await projectPage.entryView.getLexemeInput()).toHaveValue(other.headword);
      await page.evaluate(() => window.dispatchEvent(new Event('answer')));
      await expect(toasts(page)).toContainText('was cleared somewhere else. Your text is kept.');
      await expect(toasts(page)).toContainText('mine');
      await expect(toasts(page)).toHaveCount(1);
    });

    test(`a message says that a ${field} text was cleared when the word is left before anybody could read the note`, async ({page}) => {
      await changeJustBeforeTheSave(page, change);
      await type(page);
      await page.evaluate(() => (document.activeElement as HTMLElement).blur());
      await expect(notes(page)).toContainText('This was cleared somewhere else');
      await expect(toasts(page)).toHaveCount(0);
      await page.getByRole('button', {name: 'Dashboard'}).click();
      await expect(toasts(page)).toContainText('was cleared somewhere else. Your text is kept.');
      await expect(toasts(page)).toContainText('mine');
    });
  }

  test('a message has the text that was deleted with a meaning', async ({page}) => {
    await changeJustBeforeTheSave(page, {example: 'their example'});
    await page.locator('button:has(.i-mdi-trash-can)').first().click();
    await page.getByRole('alertdialog').getByRole('button', {name: /^Delete/}).click();
    await expect(toasts(page)).toContainText('their example');
  });

  const named = (page: Page) => notes(page).or(toasts(page).filter({hasText: 'somewhere else'})).first();

  test('what "Restore" replaces with the typed text is named', async ({page}) => {
    const gloss = await projectPage.entryView.getGlossInput(0, 'Eng');
    await gloss.fill('mine');
    // Somebody else changed the text and deleted the word before this page heard of either
    await page.evaluate(async (id) => {
      const {demoApi, setHistoryService} = window.__PLAYWRIGHT_UTILS__;
      const theirs: IEntry = structuredClone((await demoApi.getEntry(id))!);
      theirs.senses[0].gloss.en = 'theirs';
      setHistoryService({
        getDeletedEntry: () => Promise.resolve({entry: theirs, deletionSynced: true}),
        restoreEntry: async () => ({entry: await demoApi.createEntry(theirs, {} as ICreateEntryOptions), leftOut: []}),
      } as unknown as IHistoryServiceJsInvokable);
      await demoApi.deleteEntry(id);
    }, entryId);
    await expect(page.getByText('This word was deleted')).toBeVisible();
    await page.getByRole('button', {name: 'Restore'}).click();
    await expect(page.getByText('This word was deleted')).toBeHidden();
    await expect.poll(() => projectPage.api.getEntryGloss(entryId, 'en')).toBe('mine');
    await expect(named(page)).toContainText('theirs');
  });

  test('what "Undo merge" replaces with the typed text is named', async ({page}) => {
    const gloss = await projectPage.entryView.getGlossInput(0, 'Eng');
    await gloss.fill('mine');
    await page.evaluate(async (id) => {
      const api = window.__PLAYWRIGHT_UTILS__.demoApi;
      const source = (await api.getEntry(id))!;
      const target = (await api.getEntries()).find((e) => e.id !== id)!;
      await api.mergeEntries(source, target, target, {});
    }, entryId);
    const alert = page.getByTestId('merged-entry-alert');
    await expect(alert).toBeVisible();
    await changeJustBeforeTheSave(page, {gloss: 'theirs'});
    await alert.getByRole('button', {name: 'Undo merge'}).click();
    await expect(alert).toBeHidden();
    await expect.poll(() => projectPage.api.getEntryGloss(entryId, 'en')).toBe('mine');
    await expect(named(page)).toContainText('theirs');
  });

  test('the note is there for formatted text too', async ({page}) => {
    await page.locator('[data-field-id="definition"] [contenteditable="true"]').first().click();
    await page.keyboard.type('mine');
    await changeElsewhere(page, {definition: 'their definition'});
    await expect(page.getByRole('status').filter({hasText: 'somewhere else'})).toContainText('Your text replaces "their definition"');
  });

  test('nothing is shown when another field changed', async ({page}) => {
    const gloss = await projectPage.entryView.getGlossInput(0, 'Eng');
    await gloss.fill('mine');
    await changeElsewhere(page, {lexeme: 'changed-lexeme'});
    await expect(await projectPage.entryView.getLexemeInput()).toHaveValue('changed-lexeme');
    await expect(gloss).toHaveValue('mine');
    await expect(page.getByText('somewhere else')).toHaveCount(0);
  });

  test('when it is deleted, the typed text can be copied and comes back with Restore', async ({page}) => {
    const gloss = await projectPage.entryView.getGlossInput(0, 'Eng');
    await gloss.fill('mine');
    await deleteElsewhere(page);
    await expect(page.getByRole('alert').filter({hasText: 'This word was deleted'})).toBeVisible();
    await expect(gloss).toHaveValue('mine');
    await expect(page.locator('[data-sonner-toast]')).toHaveCount(0);

    await gloss.blur();
    const toast = page.locator('[data-sonner-toast]');
    await expect(toast).toContainText('was deleted while you were changing it');
    await expect(toast).toContainText('mine');
    await expect(gloss).toHaveValue('mine');

    await page.evaluate(() => {
      const api = window.__PLAYWRIGHT_UTILS__.demoApi as Partial<typeof window.__PLAYWRIGHT_UTILS__.demoApi>;
      delete api.getEntry; // back to the demo's own
      delete api.updateEntry;
    });
    await page.getByRole('button', {name: 'Restore'}).click();
    await expect(page.getByRole('alert').filter({hasText: 'This word was deleted'})).toBeHidden();
    expect(await projectPage.api.getEntryGloss(entryId, 'en')).toBe('mine');
  });

  for (const {what, field} of [
    {what: 'Add meaning', field: '[data-field-id="definition"]'},
    {what: 'Add example', field: '[data-field-id="sentence"]'},
  ]) {
    test(`when it is deleted, the text in the ${what} dialog stays, and can be copied`, async ({page}) => {
      await page.getByRole('button', {name: what}).first().click();
      const dialog = page.getByRole('dialog');
      const input = dialog.locator(`${field} [contenteditable="true"]`).first();
      await input.click();
      await page.keyboard.type('my text');
      await deleteElsewhere(page);
      await expect(page.getByText('This word was deleted')).toBeVisible();
      await expect(input).toHaveText('my text');
      await expect(input).toBeFocused();

      await dialog.getByRole('button', {name: what}).click();
      const toast = page.locator('[data-sonner-toast]');
      await expect(toast).toContainText('was deleted while you were changing it');
      await expect(toast).toContainText('my text');
      await expect(dialog).toBeHidden();
      await expect(page.getByRole('button', {name: what})).toHaveCount(0);
    });
  }

  test('an example for a meaning that is deleted meanwhile is shown to copy', async ({page}) => {
    await page.getByRole('button', {name: 'Add example'}).first().click();
    const dialog = page.getByRole('dialog');
    await dialog.locator('[contenteditable="true"]').first().click();
    await page.keyboard.type('my example');
    await page.evaluate(async (id) => {
      const api = window.__PLAYWRIGHT_UTILS__.demoApi;
      await api.deleteSense(id, (await api.getEntry(id))!.senses[0].id);
    }, entryId);
    await expect(page.locator('[data-field-id="gloss"]').filter({visible: true})).toHaveCount(0);
    await dialog.getByRole('button', {name: 'Add example'}).click();
    const toast = page.locator('[data-sonner-toast]');
    await expect(toast).toContainText('was removed or moved while you were changing it');
    await expect(toast).toContainText('my example');
    await expect(dialog).toBeHidden();
  });
});
