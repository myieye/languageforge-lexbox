import {expect, test, type Page} from '@playwright/test';

import type {IEntry} from '$lib/dotnet-types';
import {DemoProjectPage} from './demo-project.page';

const DISCONNECTED = "Not saved yet: your last changes will be saved when the connection is back. Don't close this page until then.";

/** Refuses a save that changes the lexeme form to something containing "refuse", and otherwise saves only what differs. */
async function refuseSomeSaves(page: Page) {
  await page.evaluate(() => {
    const api = window.__PLAYWRIGHT_UTILS__.demoApi;
    const updateEntry = api.updateEntry.bind(api);
    api.updateEntry = async (before, after) => {
      const current = (await api.getEntry(after.id))!;
      const lexemeForm = before.lexemeForm.seh === after.lexemeForm.seh ? current.lexemeForm : after.lexemeForm;
      if (lexemeForm.seh.includes('refuse')) throw new Error('Simulated refusal');
      const senses = JSON.stringify(before.senses) === JSON.stringify(after.senses) ? current.senses : after.senses;
      return updateEntry(before, {...after, lexemeForm, senses});
    };
  });
}

function connection(page: Page, state: 'lost' | 'restored') {
  return page.evaluate((state) => window.dispatchEvent(new Event(`fwlite-connection-${state}`)), state);
}

function unsavedAlert(page: Page, text: string) {
  return page.getByRole('alert').filter({hasText: text});
}

test.describe('Edits that could not be saved', () => {
  let projectPage: DemoProjectPage;
  let entryId: string;
  let headword: string;
  let originalLexeme: string;

  test.beforeEach(async ({page}) => {
    projectPage = new DemoProjectPage(page);
    await projectPage.goto();
    ({entryId, headword} = await projectPage.api.getEntryWithEnglishGloss());
    originalLexeme = await projectPage.api.getEntryLexeme(entryId);
    await projectPage.selectEntryByFilter(headword);
  });

  function notSavedMessage(page: Page) {
    return page.locator('[data-sonner-toast]').filter({hasText: /Some of your last changes to ".+" were not saved/});
  }

  test('a refused change is shown to copy, the entry is refreshed and nothing old is sent again', async ({page}) => {
    await refuseSomeSaves(page);
    const lexeme = await projectPage.entryView.getLexemeInput();
    await lexeme.fill('refuse me');
    await lexeme.blur();
    await expect(notSavedMessage(page)).toContainText('refuse me');
    await page.waitForTimeout(300); // by now the error itself would cover the message
    await expect(notSavedMessage(page)).toHaveAttribute('data-front', 'true');
    await expect(page.getByText('Simulated refusal')).toHaveCount(0);
    await expect(lexeme).toHaveValue(originalLexeme);

    await projectPage.entryView.editGloss('later-gloss', 0, 'Eng');
    await expect.poll(() => projectPage.api.getEntryGloss(entryId, 'en')).toBe('later-gloss');
    await page.evaluate(async (id) => {
      const api = window.__PLAYWRIGHT_UTILS__.demoApi;
      const entry = (await api.getEntry(id))!;
      const [first, ...others] = structuredClone(entry.senses);
      await api.updateEntry(entry, {...entry, senses: [{...first, gloss: {...first.gloss, en: 'newer-elsewhere'}}, ...others]});
    }, entryId);
    await expect(await projectPage.entryView.getGlossInput(0, 'Eng')).toHaveValue('newer-elsewhere');

    await lexeme.fill('fine');
    await lexeme.blur();
    await expect.poll(() => projectPage.api.getEntryLexeme(entryId)).toBe('fine');
    expect(await projectPage.api.getEntryGloss(entryId, 'en')).toBe('newer-elsewhere');
    await expect(notSavedMessage(page)).toHaveCount(1);
  });

  test('the message about a refused text goes away once the longer text is saved', async ({page}) => {
    // Like a locked database: the first save gives up late, the next one is in time
    await page.evaluate(() => {
      const api = window.__PLAYWRIGHT_UTILS__.demoApi;
      const updateEntry = api.updateEntry.bind(api);
      const until = (name: string) => new Promise<void>((resolve) => window.addEventListener(name, () => resolve(), {once: true}));
      const refused = until('test-refuse');
      const saved = until('test-save');
      api.updateEntry = async (before, after) => {
        await refused;
        if (after.lexemeForm.seh === 'typed') throw new Error('Simulated refusal');
        await saved;
        return updateEntry(before, after);
      };
    });
    const lexeme = await projectPage.entryView.getLexemeInput();
    await lexeme.fill('typed');
    await lexeme.blur();
    await lexeme.fill('typed and more');
    await lexeme.blur();
    await page.evaluate(() => window.dispatchEvent(new Event('test-refuse')));
    await expect(notSavedMessage(page)).toContainText('typed');
    await page.evaluate(() => window.dispatchEvent(new Event('test-save')));
    await expect.poll(() => projectPage.api.getEntryLexeme(entryId)).toBe('typed and more');
    await expect(notSavedMessage(page)).toHaveCount(0);
    await expect(lexeme).toHaveValue('typed and more');
  });

  test('text typed in a new sense that the backend refuses is shown to copy', async ({page}) => {
    await page.evaluate(() => {
      const api = window.__PLAYWRIGHT_UTILS__.demoApi;
      api.updateEntry = async () => {
        await new Promise<void>((resolve) => window.addEventListener('test-save', () => resolve(), {once: true}));
        throw new Error('Simulated refusal');
      };
    });
    const senses = await projectPage.entryView.getSenseCount();
    await projectPage.entryView.addSense('added');
    const gloss = await projectPage.entryView.getGlossInput(senses, 'Eng');
    await gloss.fill('typed later');
    await page.evaluate(() => window.dispatchEvent(new Event('test-save')));

    await expect(page.locator('[data-field-id="gloss"]')).toHaveCount(senses);
    await expect(page.locator('[data-sonner-toast]').filter({hasText: /Part of ".+" was removed or moved while you were changing it/}).filter({hasText: 'typed later'})).toHaveCount(1);
    await expect(notSavedMessage(page).filter({hasText: 'added'})).toHaveCount(1);
  });

  test('a save that takes long does not hold up opening another entry', async ({page}) => {
    await page.evaluate(() => {
      const api = window.__PLAYWRIGHT_UTILS__.demoApi;
      const updateEntry = api.updateEntry.bind(api);
      api.updateEntry = async (before, after) => {
        const calls = JSON.parse(sessionStorage.getItem('test-calls') ?? '[]') as unknown[];
        sessionStorage.setItem('test-calls', JSON.stringify([...calls, [before.senses[0].gloss.en, after.senses[0].gloss.en]]));
        await new Promise<void>((resolve) => window.addEventListener('test-save', () => resolve(), {once: true}));
        return updateEntry(before, after);
      };
    });
    const originalGloss = await projectPage.api.getEntryGloss(entryId, 'en');
    await projectPage.entryView.editGloss('slow', 0, 'Eng');
    const {entryId: otherId, headword: other} = await projectPage.api.getEntryAtIndex(30);
    await projectPage.selectEntryByFilter(other);
    const otherLexeme = await projectPage.api.getEntryLexeme(otherId);
    await expect(await projectPage.entryView.getLexemeInput()).toHaveValue(otherLexeme);
    expect(await projectPage.api.getEntryGloss(entryId, 'en')).not.toBe('slow');

    // reopened before it is saved, the entry still shows the edit
    await projectPage.selectEntryByFilter(headword);
    await expect.poll(async () => (await projectPage.entryView.getGlossInput(0, 'Eng')).inputValue()).toBe('slow');
    const lexeme = await projectPage.entryView.getLexemeInput();
    await lexeme.fill('edited meanwhile');
    await lexeme.blur();
    const calls = () => page.evaluate(() => JSON.parse(sessionStorage.getItem('test-calls')!) as unknown);
    await expect.poll(calls).toEqual([[originalGloss, 'slow'], ['slow', 'slow']]);
    await page.evaluate(() => window.dispatchEvent(new Event('test-save')));
    await expect.poll(() => projectPage.api.getEntryGloss(entryId, 'en')).toBe('slow');
  });

  test('without a connection they stay on screen and are saved when it is back', async ({page}) => {
    await connection(page, 'lost');
    await projectPage.entryView.editGloss('typed-offline', 0, 'Eng');
    await expect(unsavedAlert(page, DISCONNECTED)).toBeVisible();
    expect(await projectPage.api.getEntryGloss(entryId, 'en')).not.toBe('typed-offline');

    // a change from elsewhere must not replace what is on screen
    await page.evaluate(async (id) => {
      const api = window.__PLAYWRIGHT_UTILS__.demoApi;
      const entry = (await api.getEntry(id))!;
      await api.updateEntry(entry, structuredClone(entry));
    }, entryId);
    await page.waitForTimeout(300);
    const gloss = await projectPage.entryView.getGlossInput(0, 'Eng');
    await expect(gloss).toHaveValue('typed-offline');

    await connection(page, 'restored');
    await expect.poll(() => projectPage.api.getEntryGloss(entryId, 'en')).toBe('typed-offline');
    await expect(unsavedAlert(page, DISCONNECTED)).toBeHidden();
    await expect(gloss).toHaveValue('typed-offline');
  });

  test('a save the connection never answered is sent again', async ({page}) => {
    await page.evaluate(() => {
      const api = window.__PLAYWRIGHT_UTILS__.demoApi;
      const updateEntry = api.updateEntry.bind(api);
      api.updateEntry = () => {
        api.updateEntry = updateEntry;
        return new Promise(() => {});
      };
    });
    await projectPage.entryView.editGloss('unanswered', 0, 'Eng');
    await connection(page, 'lost');
    await expect(unsavedAlert(page, DISCONNECTED)).toBeVisible();
    await connection(page, 'restored');
    await expect.poll(() => projectPage.api.getEntryGloss(entryId, 'en')).toBe('unanswered');
    await expect(unsavedAlert(page, DISCONNECTED)).toBeHidden();
  });

  test('text still being typed counts as unsaved when the connection drops', async ({page}) => {
    const gloss = await projectPage.entryView.getGlossInput(0, 'Eng');
    await gloss.fill('half-typed');
    await connection(page, 'lost');
    await expect(unsavedAlert(page, DISCONNECTED)).toBeVisible();
    await expect(gloss).toBeFocused();
    await connection(page, 'restored');
    await expect.poll(() => projectPage.api.getEntryGloss(entryId, 'en')).toBe('half-typed');
  });

  test('changes missed while disconnected show up when the connection is back', async ({page}) => {
    await connection(page, 'lost');
    await page.evaluate(() => {
      const api = window.__PLAYWRIGHT_UTILS__.demoApi;
      const getEntry = api.getEntry.bind(api);
      api.getEntry = async (id) => ({...(await getEntry(id))!, citationForm: {seh: 'changed elsewhere'}});
    });
    await connection(page, 'restored');
    await expect(page.locator('[data-field-id="citationForm"] input').first()).toHaveValue('changed elsewhere');
  });

  test('they are put back and saved after the page reloads', async ({page}) => {
    await connection(page, 'lost');
    const gloss = await projectPage.entryView.getGlossInput(0, 'Eng');
    await gloss.fill('typed-before-reload'); // still focused

    await page.reload();

    await expect(await projectPage.entryView.getGlossInput(0, 'Eng')).toHaveValue('typed-before-reload');
    await expect.poll(() => projectPage.api.getEntryGloss(entryId, 'en')).toBe('typed-before-reload');
    expect(await page.evaluate(() => Object.keys(sessionStorage).filter((k) => k.startsWith('unsaved-entry')))).toEqual([]);
  });

  test('after a reload they do not overwrite a newer text, but are shown to copy', async ({page}) => {
    await connection(page, 'lost');
    const originalGloss = await projectPage.api.getEntryGloss(entryId, 'en');
    // also occurs elsewhere in the entry
    await projectPage.entryView.editGloss(originalLexeme, 0, 'Eng');
    // The demo project always reloads in its first state, so age the stored edit instead
    await page.evaluate(() => {
      const key = Object.keys(sessionStorage).find((k) => k.startsWith('unsaved-entry'))!;
      const edit = JSON.parse(sessionStorage.getItem(key)!) as {before: IEntry}[];
      edit[0].before.senses[0].gloss.en = 'an older gloss';
      sessionStorage.setItem(key, JSON.stringify(edit));
    });
    await page.reload();
    await expect(notSavedMessage(page)).toContainText(originalLexeme);
    await expect(await projectPage.entryView.getGlossInput(0, 'Eng')).toHaveValue(originalGloss);
    expect(await projectPage.api.getEntryGloss(entryId, 'en')).toBe(originalGloss);
  });

  test('they are shown to copy if the entry was deleted meanwhile', async ({page}) => {
    await connection(page, 'lost');
    await projectPage.entryView.editGloss('typed-offline', 0, 'Eng');
    await page.evaluate(() => {
      window.__PLAYWRIGHT_UTILS__.demoApi.getEntry = () => Promise.resolve(undefined as unknown as IEntry);
    });
    await connection(page, 'restored');
    await expect(page.locator('[data-sonner-toast]').filter({hasText: /".+" was deleted while you were changing it/}))
      .toContainText('typed-offline');
    await expect(unsavedAlert(page, DISCONNECTED)).toBeHidden();
  });

  test('they are not put into an entry with the same id in another type of project', async ({page}) => {
    await connection(page, 'lost');
    const originalGloss = await projectPage.api.getEntryGloss(entryId, 'en');
    await projectPage.entryView.editGloss('typed-in-fwdata', 0, 'Eng');
    await page.evaluate(() => {
      const key = Object.keys(sessionStorage).find((k) => k.startsWith('unsaved-entry'))!;
      sessionStorage.setItem(key.replace(':crdt:', ':fwdata:'), sessionStorage.getItem(key)!);
      if (key.includes(':crdt:')) sessionStorage.removeItem(key);
    });
    await page.reload();
    await expect(await projectPage.entryView.getGlossInput(0, 'Eng')).toHaveValue(originalGloss);
    await page.waitForTimeout(500);
    expect(await projectPage.api.getEntryGloss(entryId, 'en')).toBe(originalGloss);
  });

  test('an edit made during a slow save only sends what changed after it', async ({page}) => {
    await page.evaluate(() => {
      const api = window.__PLAYWRIGHT_UTILS__.demoApi;
      const updateEntry = api.updateEntry.bind(api);
      api.updateEntry = async (before, after) => {
        const calls = JSON.parse(sessionStorage.getItem('test-calls') ?? '[]') as unknown[];
        sessionStorage.setItem('test-calls', JSON.stringify([...calls, [before.lexemeForm.seh, after.lexemeForm.seh]]));
        await new Promise((resolve) => setTimeout(resolve, 700));
        return updateEntry(before, after);
      };
    });
    const lexeme = await projectPage.entryView.getLexemeInput();
    await lexeme.fill('first');
    await lexeme.blur();
    await lexeme.fill('second');
    await lexeme.blur();
    await expect.poll(() => projectPage.api.getEntryLexeme(entryId)).toBe('second');
    await expect(lexeme).toHaveValue('second');
    expect(await page.evaluate(() => JSON.parse(sessionStorage.getItem('test-calls')!) as unknown))
      .toEqual([[originalLexeme, 'first'], ['first', 'second']]);
  });

  /** Saves reach the backend, but nothing is answered. */
  async function loseAnswers(page: Page) {
    await page.evaluate(() => {
      const api = window.__PLAYWRIGHT_UTILS__.demoApi;
      const updateEntry = api.updateEntry.bind(api);
      api.updateEntry = async (before, after) => {
        const calls = JSON.parse(sessionStorage.getItem('test-calls') ?? '[]') as unknown[];
        sessionStorage.setItem('test-calls', JSON.stringify([...calls, [before.lexemeForm.seh, after.lexemeForm.seh]]));
        await updateEntry(before, after);
        return new Promise(() => {});
      };
      Object.assign(window, {answerAgain: () => (api.updateEntry = updateEntry)});
    });
  }

  function answerAgain(page: Page) {
    return page.evaluate(() => (window as unknown as {answerAgain: () => void}).answerAgain());
  }

  test('an edit made during a save is sent at once, as a closing page sends nothing later', async ({page}) => {
    await loseAnswers(page);
    const lexeme = await projectPage.entryView.getLexemeInput();
    await lexeme.fill('first');
    await lexeme.blur();
    await lexeme.fill('second');

    await page.reload();

    expect(await page.evaluate(() => JSON.parse(sessionStorage.getItem('test-calls')!) as unknown))
      .toEqual([[originalLexeme, 'first'], ['first', 'second']]);
  });

  test('typing the old text again after an unanswered save is saved too', async ({page}) => {
    await loseAnswers(page);
    const lexeme = await projectPage.entryView.getLexemeInput();
    await lexeme.fill('landed');
    await lexeme.blur();
    await expect.poll(() => projectPage.api.getEntryLexeme(entryId)).toBe('landed');
    await connection(page, 'lost');
    await lexeme.fill(originalLexeme);
    await lexeme.blur();
    await answerAgain(page);
    await connection(page, 'restored');
    await expect.poll(() => projectPage.api.getEntryLexeme(entryId)).toBe(originalLexeme);
    await expect(lexeme).toHaveValue(originalLexeme);
    await expect(notSavedMessage(page)).toHaveCount(0);
  });

  test('several edits to one field without a connection are put back as the last one', async ({page}) => {
    const lexeme = await projectPage.entryView.getLexemeInput();
    await connection(page, 'lost');
    for (const text of ['one', 'two', 'three']) {
      await lexeme.fill(text);
      await lexeme.blur();
    }
    // session storage is small: none was sent, so they are kept as one
    const kept = await page.evaluate(() => {
      const key = Object.keys(sessionStorage).find((k) => k.startsWith('unsaved-entry'))!;
      return (JSON.parse(sessionStorage.getItem(key)!) as {after: IEntry}[]).map((e) => e.after.lexemeForm.seh);
    });
    expect(kept).toEqual(['three']);
    await connection(page, 'restored');
    await expect.poll(() => projectPage.api.getEntryLexeme(entryId)).toBe('three');
    await expect(notSavedMessage(page)).toHaveCount(0);
  });

  test('typing while they are put back does not undo a change from elsewhere', async ({page}) => {
    await connection(page, 'lost');
    await projectPage.entryView.editGloss('typed-offline', 0, 'Eng');
    await page.evaluate(async (id) => {
      const api = window.__PLAYWRIGHT_UTILS__.demoApi;
      const entry = (await api.getEntry(id))!;
      await api.updateEntry(entry, {...structuredClone(entry), citationForm: {seh: 'changed elsewhere'}});
      // like the real backend, save slowly, in order, and only what differs
      const updateEntry = api.updateEntry.bind(api);
      let lastSave: Promise<unknown> = Promise.resolve();
      async function save(before: IEntry, after: IEntry) {
        await lastSave;
        document.body.dataset.saving = 'true';
        await new Promise((resolve) => setTimeout(resolve, 1000));
        const current = (await api.getEntry(after.id))!;
        const changed = Object.entries(after)
          .filter(([key, value]) => JSON.stringify(before[key as keyof IEntry]) !== JSON.stringify(value));
        return updateEntry(current, {...current, ...Object.fromEntries(changed)});
      }
      api.updateEntry = (before, after) => {
        const saving = save(before, after);
        lastSave = saving;
        return saving;
      };
    }, entryId);
    await connection(page, 'restored');
    await expect(page.locator('body')).toHaveAttribute('data-saving');
    const lexeme = await projectPage.entryView.getLexemeInput();
    await lexeme.fill('typed meanwhile');
    await lexeme.blur();
    await expect.poll(() => projectPage.api.getEntryLexeme(entryId)).toBe('typed meanwhile');
    await expect(page.locator('[data-field-id="citationForm"] input').first()).toHaveValue('changed elsewhere');
    const saved = (await projectPage.api.getEntry(entryId)) as IEntry;
    expect(saved.citationForm.seh).toBe('changed elsewhere');
    expect(saved.senses[0].gloss.en).toBe('typed-offline');
  });

  test('a slower answer for an entry that was left again does not replace the one that is open', async ({page}) => {
    await projectPage.entriesList.filterByText('');
    const slowId = await projectPage.api.getEntryIdAtIndex(1);
    const wantedId = await projectPage.api.getEntryIdAtIndex(2);
    await page.evaluate((slowId) => {
      const api = window.__PLAYWRIGHT_UTILS__.demoApi;
      const getEntry = api.getEntry.bind(api);
      api.getEntry = async (id) => {
        if (id === slowId) await new Promise((resolve) => setTimeout(resolve, 1500));
        return getEntry(id);
      };
    }, slowId);
    await projectPage.entriesList.selectEntryByIndex(1);
    await page.waitForTimeout(200);
    await projectPage.entriesList.selectEntryByIndex(2);
    const wantedLexeme = await projectPage.api.getEntryLexeme(wantedId);
    const lexeme = await projectPage.entryView.getLexemeInput();
    await expect(lexeme).toHaveValue(wantedLexeme);
    await page.waitForTimeout(1800);
    await expect(lexeme).toHaveValue(wantedLexeme);
    await lexeme.fill('typed in the open entry');
    await lexeme.blur();
    await expect.poll(() => projectPage.api.getEntryLexeme(wantedId)).toBe('typed in the open entry');
  });

  test('an entry closed and opened again during a save still takes over changes from elsewhere', async ({page}) => {
    await page.evaluate(() => {
      const api = window.__PLAYWRIGHT_UTILS__.demoApi;
      const updateEntry = api.updateEntry.bind(api);
      api.updateEntry = async (before, after) => {
        api.updateEntry = updateEntry;
        await new Promise<void>((resolve) => window.addEventListener('test-save', () => resolve(), {once: true}));
        const saved = await updateEntry(before, {...after, citationForm: {seh: 'changed elsewhere'}});
        await new Promise((resolve) => setTimeout(resolve, 500)); // the change event comes before the answer
        return saved;
      };
    });
    await projectPage.entryView.editGloss('slow', 0, 'Eng');
    await page.getByRole('button', {name: 'Dashboard'}).click();
    await expect(projectPage.entryView.lexemeFormField).toBeHidden();
    await page.goBack();
    await expect(await projectPage.entryView.getGlossInput(0, 'Eng')).toHaveValue('slow');
    await page.evaluate(() => window.dispatchEvent(new Event('test-save')));
    await expect(page.locator('[data-field-id="citationForm"] input').first()).toHaveValue('changed elsewhere');
    await expect(await projectPage.entryView.getGlossInput(0, 'Eng')).toHaveValue('slow');
  });

  test('an edit made while earlier ones are about to be put back waits for them', async ({page}) => {
    const lexeme = await projectPage.entryView.getLexemeInput();
    await connection(page, 'lost');
    await lexeme.fill('offline');
    await lexeme.blur();
    await page.evaluate(() => {
      const api = window.__PLAYWRIGHT_UTILS__.demoApi;
      const getEntry = api.getEntry.bind(api);
      api.getEntry = async (id) => {
        await new Promise<void>((resolve) => window.addEventListener('test-get', () => resolve(), {once: true}));
        return getEntry(id);
      };
      Object.assign(window, {answerGets: () => {
        api.getEntry = getEntry;
        window.dispatchEvent(new Event('test-get'));
      }});
    });
    await connection(page, 'restored');
    await lexeme.fill('online again');
    await lexeme.blur();
    await page.waitForTimeout(500);
    await page.evaluate(() => (window as unknown as {answerGets: () => void}).answerGets());
    await expect.poll(() => projectPage.api.getEntryLexeme(entryId)).toBe('online again');
    await page.waitForTimeout(500);
    await expect(notSavedMessage(page)).toHaveCount(0);
    await expect(lexeme).toHaveValue('online again');
  });

  test('they are saved when the connection is back, even after leaving the entry list', async ({page}) => {
    await connection(page, 'lost');
    const gloss = await projectPage.entryView.getGlossInput(0, 'Eng');
    await gloss.fill('typed before leaving'); // still focused when the entry view is removed
    await page.evaluate(() => [...document.querySelectorAll<HTMLElement>('a, button')].find((e) => e.textContent?.trim() === 'Dashboard')!.click());
    await expect(projectPage.entryView.lexemeFormField).toBeHidden();
    await expect(page.locator('[data-sonner-toast]').filter({hasText: 'They will be saved when the connection is back'})).toBeVisible();

    await connection(page, 'restored');
    await expect.poll(() => projectPage.api.getEntryGloss(entryId, 'en')).toBe('typed before leaving');
  });

  test('an entry opened while another has unsaved edits is not reported as unsaved', async ({page}) => {
    const {entryId: otherId, headword: other} = await projectPage.api.getEntryAtIndex(30);
    // like Blazor, answer nothing without a connection
    await page.evaluate(() => {
      const api = window.__PLAYWRIGHT_UTILS__.demoApi;
      const getEntry = api.getEntry.bind(api);
      api.getEntry = () => new Promise(() => {});
      Object.assign(window, {answerGets: () => (api.getEntry = getEntry)});
    });
    await connection(page, 'lost');
    await projectPage.entryView.editGloss('typed-offline', 0, 'Eng');
    await projectPage.entriesList.filterByText(other);
    await projectPage.entriesList.selectEntryByIndex(0);
    await page.evaluate(() => (window as unknown as {answerGets: () => void}).answerGets());
    await connection(page, 'restored');
    await expect.poll(() => projectPage.api.getEntryGloss(entryId, 'en')).toBe('typed-offline');
    await expect(await projectPage.entryView.getLexemeInput()).toHaveValue(await projectPage.api.getEntryLexeme(otherId));
    await expect(notSavedMessage(page)).toHaveCount(0);
    await expect(unsavedAlert(page, DISCONNECTED)).toBeHidden();
  });

  test('they are saved after a reload without opening the entry', async ({page}) => {
    await connection(page, 'lost');
    await projectPage.entryView.editGloss('typed-offline', 0, 'Eng');
    await page.goto('/testing/project-view/dashboard');
    await page.waitForFunction(() => window.__PLAYWRIGHT_UTILS__?.demoApi);
    await expect.poll(() => projectPage.api.getEntryGloss(entryId, 'en')).toBe('typed-offline');
  });
});

test.describe('A deletion elsewhere', () => {
  let projectPage: DemoProjectPage;
  let entryId: string;
  let headword: string;

  test.beforeEach(async ({page}) => {
    projectPage = new DemoProjectPage(page);
    await projectPage.goto();
    ({entryId, headword} = await projectPage.api.getEntryWithEnglishGloss());
  });

  /** Holds back what the page loads from now on, with the entry as it is when it asks. */
  async function holdLoads(page: Page) {
    await page.evaluate(() => {
      const api = window.__PLAYWRIGHT_UTILS__.demoApi;
      const getEntry = api.getEntry.bind(api);
      api.getEntry = async (id) => {
        const loaded = getEntry(id);
        document.documentElement.dataset.held = id;
        await new Promise<void>((resolve) => window.addEventListener('test-load', () => resolve(), {once: true}));
        return loaded;
      };
    });
  }

  async function deleteWhileLoading(page: Page) {
    await expect(page.locator(`html[data-held="${entryId}"]`)).toBeAttached();
    await projectPage.api.deleteEntry(entryId);
    await page.evaluate(() => window.dispatchEvent(new Event('test-load')));
    await page.waitForTimeout(600); // the demo takes 300 ms to load
    await expect(page.getByRole('button', {name: 'Restore'})).toBeVisible();
    await expect(await projectPage.entryView.getLexemeInput()).toHaveAttribute('readonly');
  }

  test('is still shown when an earlier refresh answers after it', async ({page}) => {
    await projectPage.selectEntryByFilter(headword);
    const entry = await projectPage.api.getEntry(entryId) as IEntry;
    await holdLoads(page);
    await page.evaluate((entry) => window.__PLAYWRIGHT_UTILS__.demoApi.updateEntry(entry, {...entry, lexemeForm: {seh: 'newer'}}), entry);
    await deleteWhileLoading(page);
    await expect(await projectPage.entryView.getLexemeInput()).toHaveValue('newer'); // so that Restore brings it back
  });

  test('is shown when it comes while the entry is being opened', async ({page}) => {
    await projectPage.entriesList.filterByText(headword);
    await holdLoads(page);
    await projectPage.entriesList.selectEntryByIndex(0);
    await deleteWhileLoading(page);
  });
  test('keeps the text that was being typed on screen, with Restore', async ({page}) => {
    await projectPage.selectEntryByFilter(headword);
    const lexeme = await projectPage.entryView.getLexemeInput();
    await lexeme.fill('typed');
    await projectPage.api.deleteEntry(entryId);
    await lexeme.blur();
    await expect(page.locator('[data-sonner-toast]').filter({hasText: 'was deleted while you were changing it'})).toContainText('typed');
    await page.waitForTimeout(600);
    await expect(lexeme).toHaveValue('typed');
    await page.getByRole('button', {name: 'Restore'}).click();
    await expect(page.getByRole('button', {name: 'Restore'})).toBeHidden();
    await expect.poll(() => projectPage.api.getEntryLexeme(entryId)).toBe('typed');
  });

  // Not by a click, which would leave the field first
  for (const [leaving, isLookupSlow] of [['page', false], ['page', true], ['reload', true]] as const) {
    test(`names the text that was being typed when the user ${leaving === 'page' ? 'goes back' : 'reloads'} without leaving the field${isLookupSlow ? ', before it is known whether the entry was merged' : ''}`, async ({page}) => {
      await page.getByRole('button', {name: 'Dashboard'}).click();
      await page.getByRole('button', {name: 'Browse'}).click();
      await projectPage.selectEntryByFilter(headword);
      const lexeme = await projectPage.entryView.getLexemeInput();
      await lexeme.fill('typed');
      if (isLookupSlow) await page.evaluate(() => { window.__PLAYWRIGHT_UTILS__.demoApi.getMergedInto = () => new Promise(() => {}); });
      await projectPage.api.deleteEntry(entryId);
      await expect(lexeme).toHaveAttribute('readonly');
      await page.waitForTimeout(500);
      await expect(lexeme).toBeFocused();
      // no answer comes any more before a reload
      if (leaving === 'reload') await page.evaluate(() => { window.__PLAYWRIGHT_UTILS__.demoApi.updateEntry = () => new Promise(() => {}); });
      if (leaving === 'page') await page.goBack();
      else await page.reload(); // the demo has the entry again then, so the text can be saved
      await expect(lexeme).toBeHidden();
      if (leaving === 'page') await expect(page.locator('[data-sonner-toast]').filter({hasText: /were not saved|while you were changing it/})).toContainText('typed');
      else await expect.poll(() => projectPage.api.getEntryLexeme(entryId).catch(() => '')).toBe('typed');
    });
  }

  test('keeps the text that is only sent when the page has closed its connection', async ({page}) => {
    await projectPage.selectEntryByFilter(headword);
    const lexeme = await projectPage.entryView.getLexemeInput();
    await lexeme.fill('typed');
    await page.evaluate(() => {
      const api = window.__PLAYWRIGHT_UTILS__.demoApi;
      api.getMergedInto = () => new Promise(() => {}); // until it is known, the text isn't sent
      const updateEntry = api.updateEntry.bind(api);
      let isClosed = false;
      window.addEventListener('pagehide', () => (isClosed = true), {capture: true});
      // Like Blazor
      api.updateEntry = (...args) => isClosed ? Promise.reject(new Error('Cannot send data if the connection is not in the Connected state')) : updateEntry(...args);
    });
    await projectPage.api.deleteEntry(entryId);
    await expect(lexeme).toHaveAttribute('readonly');
    await page.reload(); // the demo has the entry again then, so the text can be saved
    await expect.poll(() => projectPage.api.getEntryLexeme(entryId).catch(() => '')).toBe('typed');
  });

  test('keeps the text when the answer comes while the page is just being reloaded, and nobody can read the message', async ({page}) => {
    await projectPage.selectEntryByFilter(headword);
    const lexeme = await projectPage.entryView.getLexemeInput();
    await lexeme.fill('typed');
    await page.evaluate(() => {
      const api = window.__PLAYWRIGHT_UTILS__.demoApi;
      const updateEntry = api.updateEntry.bind(api);
      api.updateEntry = (...args) => updateEntry(...args).catch((error) => {
        sessionStorage.setItem('test-refused', 'yes');
        throw error;
      });
    });
    await projectPage.api.deleteEntry(entryId);
    await expect(lexeme).toHaveAttribute('readonly');
    await page.route('**/testing/**', async (route) => {
      if (route.request().isNavigationRequest()) await new Promise((resolve) => setTimeout(resolve, 1000));
      await route.continue();
    });
    await page.reload(); // the demo has the entry again then, so the text can be saved
    expect(await page.evaluate(() => sessionStorage.getItem('test-refused'))).toBe('yes');
    await expect.poll(() => projectPage.api.getEntryLexeme(entryId).catch(() => '')).toBe('typed');
  });

  for (const isReloaded of [false, true]) {
    test(`names the text that was being typed when the connection drops before it is known whether the entry was merged${isReloaded ? ', and the page reloads' : ''}`, async ({page}) => {
      await projectPage.selectEntryByFilter(headword);
      const lexeme = await projectPage.entryView.getLexemeInput();
      await lexeme.fill('typed');
      // A call whose connection drops is never answered
      await page.evaluate(() => { window.__PLAYWRIGHT_UTILS__.demoApi.getMergedInto = () => new Promise(() => {}); });
      await projectPage.api.deleteEntry(entryId);
      await expect(lexeme).toHaveAttribute('readonly');
      await connection(page, 'lost');
      if (isReloaded) await page.reload(); // the demo has the entry again then, so the text can be saved
      else {
        await page.evaluate(() => { delete (window.__PLAYWRIGHT_UTILS__.demoApi as Partial<typeof window.__PLAYWRIGHT_UTILS__.demoApi>).getMergedInto; });
        await connection(page, 'restored');
      }
      if (isReloaded) await expect.poll(() => projectPage.api.getEntryLexeme(entryId).catch(() => '')).toBe('typed');
      else await expect(page.locator('[data-sonner-toast]').filter({hasText: /were not saved|while you were changing it/})).toContainText('typed');
    });
  }

  /** Restores the entry as the backend does, but its answer waits until the returned function is called. */
  async function restoreWithLateAnswer(page: Page) {
    await projectPage.selectEntryByFilter(headword);
    await projectPage.api.deleteEntry(entryId);
    await page.evaluate(() => {
      const api = window.__PLAYWRIGHT_UTILS__.demoApi;
      const createEntry = api.createEntry.bind(api);
      api.createEntry = async (...args) => {
        const answer = JSON.parse(JSON.stringify(await createEntry(...args))) as IEntry;
        await new Promise<void>((resolve) => window.addEventListener('test-answer', () => resolve()));
        return answer;
      };
    });
    await page.getByRole('button', {name: 'Restore'}).click();
    await expect.poll(() => projectPage.api.getEntry(entryId)).toBeTruthy();
    await page.waitForTimeout(600); // the demo takes 300 ms to load
    return async () => {
      await page.evaluate(() => window.dispatchEvent(new Event('test-answer')));
      await page.waitForTimeout(500);
    };
  }

  test('a late answer to a restore does not bring back an older text, which would then be typed on', async ({page}) => {
    const answer = await restoreWithLateAnswer(page);
    // Not all of its text may be back yet
    await expect(await projectPage.entryView.getGlossInput(0, 'Eng')).toHaveAttribute('readonly');
    const entry = await projectPage.api.getEntry(entryId) as IEntry;
    await page.evaluate((entry) => {
      const [sense, ...senses] = entry.senses;
      return window.__PLAYWRIGHT_UTILS__.demoApi.updateEntry(entry, {...entry, senses: [{...sense, gloss: {...sense.gloss, en: 'typed'}}, ...senses]});
    }, entry);
    await answer();

    const gloss = await projectPage.entryView.getGlossInput(0, 'Eng');
    await gloss.focus();
    await page.keyboard.press('End');
    await page.keyboard.type(' more');
    await gloss.blur();
    await expect.poll(() => projectPage.api.getEntryGloss(entryId, 'en')).toBe('typed more');
    await expect(gloss).toHaveValue('typed more');
  });

  test('a late answer to a restore does not cover another entry that was opened meanwhile', async ({page}) => {
    await projectPage.api.createEntryWithForms({seh: 'qother'});
    const answer = await restoreWithLateAnswer(page);
    await projectPage.selectEntryByFilter('qother');
    const lexeme = await projectPage.entryView.getLexemeInput();
    await expect(lexeme).toHaveValue('qother');
    await answer();
    await expect(lexeme).toHaveValue('qother');
  });
});
