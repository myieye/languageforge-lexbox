import {expect, test, type Page} from '@playwright/test';
import {STORAGE_KEY as RELEASE_CHANNEL_KEY} from '../../src/lib/feature-flags/feature-flags';
import {openPage} from './add-words.page';
import {DemoProjectPage} from './demo-project.page';

/** Where features that were built side by side meet. */
test.describe('The question about the view', () => {
  const card = (page: Page) => page.getByRole('region', {name: 'How should your dictionary look?'});
  const goTo = async (page: Page, name: string) => {
    await page.getByRole('button', {name: 'Toggle Sidebar'}).filter({visible: true}).first().click();
    await page.getByRole('dialog').getByRole('button', {name}).click();
    await expect(page.getByRole('dialog')).toBeHidden();
  };

  test('waits while somebody new adds words on a phone, and is asked with the words', async ({page}) => {
    await page.setViewportSize({width: 360, height: 640});
    await page.addInitScript(() => localStorage.getItem('StartView') ?? localStorage.setItem('StartView', 'ask:3'));
    const ui = await openPage(page);
    await page.getByRole('button', {name: 'Type a word'}).click();
    await ui.word.fill('zzfirst');
    await ui.word.press('Enter');
    await expect(ui.card).toHaveAttribute('data-status', 'saved');
    await expect(card(page)).toBeHidden();
    const stored = () => page.evaluate(() => localStorage.getItem('StartView'));
    expect(await stored()).toBe('ask:2'); // from before the reload in openPage

    await goTo(page, 'Browse');
    await expect(card(page)).toBeVisible();
    await expect.poll(stored).toBe('ask:1');
    await card(page).getByRole('button', {name: 'FieldWorks Classic'}).click();
    await expect(card(page)).toBeHidden();
    // It would lie over the menu, and stay as long as the mouse is on it
    await expect(page.getByText('You can change this with View options')).toBeHidden({timeout: 15_000});

    await goTo(page, 'Add words');
    await expect(ui.card).toContainText('zzfirst');
    expect(await stored()).toBe('FieldWorks');
  });
});

test.describe('A word list', () => {
  test('knows the words that were merged, taken apart, deleted and restored meanwhile', async ({page}) => {
    await openPage(page, true);
    const [kept, merged] = await page.evaluate(async () => {
      const api = window.__PLAYWRIGHT_UTILS__.demoApi;
      const some = (await api.getEntries({offset: 0, count: 100} as never)).find(e => e.senses.length)!;
      const make = async (word: string, gloss: string) => {
        const id = crypto.randomUUID();
        await api.createEntry({...some, id, lexemeForm: {seh: word}, citationForm: {}, components: [], complexForms: [],
          senses: [{...some.senses[0], id: crypto.randomUUID(), entryId: id, parentSenseId: undefined, gloss: {en: gloss}, exampleSentences: []}]}, {} as never);
        return id;
      };
      return [await make('zzkept', 'zzsea'), await make('zzmerged', 'zzwater')];
    });
    await page.getByRole('button', {name: 'List of meanings'}).click();
    await page.getByLabel('One meaning per line').fill('zzwater\nzzmoon');
    await page.getByRole('button', {name: /^Start with/}).click();
    const prompt = page.getByTestId('prompt');
    const existing = page.getByTestId('existing-words').getByRole('listitem');
    await expect(prompt).toHaveText('zzmoon'); // the other one has its word
    await page.getByRole('button', {name: 'Back', exact: true}).click();
    await expect(existing).toHaveText(['zzmerged']);

    await page.evaluate(async ([kept, merged]) => {
      const api = window.__PLAYWRIGHT_UTILS__.demoApi;
      const [source, target] = [(await api.getEntry(merged))!, (await api.getEntry(kept))!];
      await api.mergeEntries(source, target, {...target, senses: [...target.senses, ...source.senses]}, {});
    }, [kept, merged]);
    await expect(existing).toHaveText(['zzkept']);

    await page.evaluate(id => window.__PLAYWRIGHT_UTILS__.demoApi.undoMergeEntries(id), merged);
    await expect(existing).toHaveText(['zzmerged']);

    const deleted = await page.evaluate(async id => {
      const api = window.__PLAYWRIGHT_UTILS__.demoApi;
      const entry = await api.getEntry(id);
      await api.deleteEntry(id);
      return entry;
    }, merged);
    await expect(existing).toHaveCount(0);
    await page.evaluate(entry => window.__PLAYWRIGHT_UTILS__.demoApi.createEntry(entry!, {} as never), deleted);
    await expect(existing).toHaveText(['zzmerged']);
  });
});

test.describe('A comment on a subsense', () => {
  for (const [size, viewport] of Object.entries({desktop: {width: 1280, height: 720}, phone: {width: 360, height: 640}})) {
    test(`goes with it to its new number and into another word (${size})`, async ({page}) => {
      await page.setViewportSize(viewport);
      await page.addInitScript(key => localStorage.setItem(key, 'comment-on-meaning'), RELEASE_CHANNEL_KEY);
      const projectPage = new DemoProjectPage(page);
      await projectPage.goto();
      const ids = await page.evaluate(async () => {
        await window.__PLAYWRIGHT_UTILS__.enableComments();
        const api = window.__PLAYWRIGHT_UTILS__.demoApi;
        const some = (await api.getEntries({offset: 0, count: 100} as never)).find(e => e.senses.length)!;
        const [source, target, move, run, walk] = Array.from({length: 5}, () => crypto.randomUUID());
        const make = (id: string, word: string, senses: [string, string, string?][]) => api.createEntry({
          ...some, id, lexemeForm: {seh: word}, citationForm: {}, components: [], complexForms: [],
          senses: senses.map(([senseId, gloss, parentSenseId]) => ({...some.senses[0], id: senseId, entryId: id, parentSenseId, gloss: {en: gloss}, definition: {}, exampleSentences: []})),
        }, {} as never);
        await make(source, 'aaatogether', [[move, 'move'], [run, 'run', move], [walk, 'walk', move]]);
        await make(target, 'aaatarget', [[crypto.randomUUID(), 'go']]);
        return {source, target, move, run, walk};
      });

      await projectPage.selectEntryByFilter('aaatogether');
      await page.getByRole('button', {name: 'Comment on meaning 1.2'}).click();
      await expect(page.getByText('About: Meaning 1.2: walk')).toBeVisible();
      await page.getByPlaceholder('Start a conversation...').fill('or is it to stroll?');
      await page.getByRole('button', {name: 'Comment', exact: true}).click();
      const heading = (name: string) => page.getByRole('heading', {name, level: 3, exact: true});
      await expect(heading('Meaning 1.2: walk')).toBeVisible();

      await page.evaluate(({source, run}) => window.__PLAYWRIGHT_UTILS__.demoApi.deleteSense(source, run), ids);
      await expect(heading('Meaning 1.1: walk')).toBeVisible();

      await page.evaluate(async ids => {
        const api = window.__PLAYWRIGHT_UTILS__.demoApi;
        const [source, target] = [(await api.getEntry(ids.source))!, (await api.getEntry(ids.target))!];
        await api.mergeEntries(source, target, {...target, senses: [...target.senses, ...source.senses]}, {});
      }, ids);
      const threads = await page.evaluate(async id => (await window.__PLAYWRIGHT_UTILS__.demoApi.getEntryComments(id)).threads.map(t => t.subjectId), ids.target);
      expect(threads).toEqual([ids.walk]);
      if (size === 'phone') return; // there the list is a page back, which other tests go through
      await projectPage.selectEntryByFilter('aaatarget');
      await expect(page.getByRole('button', {name: 'Comments on meaning 2.1, 1 open conversation', exact: true})).toBeVisible();
    });
  }
});
