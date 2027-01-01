import {expect, test, type Page} from '@playwright/test';
import type {ICommentThread} from '$lib/dotnet-types/generated-types/MiniLcm/Models/ICommentThread';
import {UserProjectRole} from '$lib/dotnet-types/generated-types/LcmCrdt/UserProjectRole';
import type {IHistoryServiceJsInvokable} from '$lib/dotnet-types/generated-types/FwLiteShared/Services/IHistoryServiceJsInvokable';
import type {IProjectData} from '$lib/dotnet-types/generated-types/LcmCrdt/IProjectData';
import {DemoProjectPage} from './demo-project.page';

const entry = {id: 'blackbird', headword: 'blackbird', homographNumber: 0};
const link = {
  type: 'AddEntryComponentChange',
  info: {entry, target: {text: 'bird', homographNumber: 0}},
};

// The demo has no history, so this answers for the backend. Pages hold what the query asks for, in order.
async function openDemoWithHistory(page: Page, projectData?: IProjectData) {
  const projectPage = new DemoProjectPage(page);
  await projectPage.goto();
  await page.evaluate(async ({entry, link, projectData}) => {
    const {demoApi, setHistoryService, setWrite} = window.__PLAYWRIGHT_UTILS__;
    const features = demoApi.supportedFeatures.bind(demoApi);
    demoApi.supportedFeatures = async () => ({...await features(), history: true});
    const metadata = {authorName: undefined, authorId: undefined, extraMetadata: {}};
    const kinds = [
      {type: 'CreateEntryChange', info: {entry}},
      {type: 'CreateSenseChange', info: {entry, target: {text: 'a bird', homographNumber: 0}}},
      link,
      {type: 'FromTheFutureChange', info: {}},
    ];
    const commits = Array.from({length: 200}, (_, i) => {
      const {type, info} = kinds[i % kinds.length];
      const commitId = `commit-${i}`;
      const change = {index: 0, commitId, entityId: `entity-${i}`, authoredModelVersion: 1, change: {$type: type, entityId: `entity-${i}`}};
      return {commitId, timestamp: new Date(Date.UTC(2026, 0, 1) - i * 60_000).toISOString(), metadata, change, info, type};
    });
    const queries: {skip: number, types?: string[]}[] = [];
    Object.assign(window, {activityQueries: queries, activityCommits: commits});
    setHistoryService({
      listActivityAuthors: () => Promise.resolve([{commitCount: 200, firstCommitDate: commits[0].timestamp}]),
      listActivityChangeTypes: () => Promise.resolve(
        ['CreateEntryChange', 'CreateSenseChange', 'AddEntryComponentChange', 'CreateCommentThreadChange', 'jsonPatch:Entry', 'jsonPatch:Sense']
          .map((key) => ({key, label: `backend ${key}`, commitCount: 1}))),
      projectActivity: (skip: number, take: number, _authors?: string[], types?: string[]) => {
        queries.push({skip, types});
        return Promise.resolve(commits.filter((c) => !types || types.includes(c.type)).slice(skip, skip + take)
          .map(({change, info, ...commit}) => ({...commit, changes: [{entity: change, info}]})));
      },
      loadChangeContext: (commitId: string) => Promise.resolve({commitId, changeIndex: 0, changeName: 'backend name', entityType: 'Unknown', affectedEntries: []}),
      getHistory: (entityId: string) => Promise.resolve([
        {...commits[0], entityId, changeIndex: 0, info: {entry: {...entry, id: entityId}}},
        {...commits[2], entityId: 'link', changeIndex: 0},
      ]),
    } as unknown as IHistoryServiceJsInvokable, projectData);
    await setWrite(true); // refetches the features
  }, {entry, link, projectData});
  return projectPage;
}

async function openActivity(page: Page, projectData?: IProjectData) {
  await openDemoWithHistory(page, projectData);
  await page.getByRole('button', {name: 'Activity', exact: true}).click();
  await expect(rows(page).first()).toBeVisible();
}

function rows(page: Page) {
  return page.getByRole('row');
}
function trigger(page: Page) {
  return page.getByRole('button', {name: /^Activity type/});
}
function queries(page: Page) {
  return page.evaluate(() => (window as unknown as {activityQueries: {skip: number, types?: string[]}[]}).activityQueries);
}

test('changes have plain names, also ones from a newer version', async ({page}) => {
  await openActivity(page);

  await expect(rows(page).nth(0)).toContainText('Created word');
  await expect(rows(page).nth(0)).toContainText('Unknown'); // no author name
  await expect(rows(page).nth(2)).toContainText(/blackbird\s*Added component\s*bird/);
  await expect(rows(page).nth(3)).toContainText('Change from a newer version of FieldWorks Lite');
  await rows(page).nth(2).click();
  await expect(page.getByText('Add component', {exact: true})).toBeVisible();
  await expect(page.getByText(/backend|FromTheFuture/)).toHaveCount(0);
});

for (const serverId of ['lexbox', undefined]) {
  test(`a project that is ${serverId ? '' : 'not '}on a server ${serverId ? 'says' : 'does not say'} that a change isn't synced`, async ({page}) => {
    await openActivity(page, {name: 'demo', code: 'demo', id: 'demo', clientId: 'demo', role: UserProjectRole.Editor, serverId});
    await rows(page).first().click();
    await expect(page.getByText('Add word', {exact: true}).or(page.getByText('Create word')).first()).toBeVisible();
    await expect(page.getByText('Not synced')).toHaveCount(serverId ? 1 : 0);
    await expect(rows(page).first().locator('.i-mdi-cloud-off-outline')).toHaveCount(serverId ? 1 : 0);
  });
}

test('a meaning without a text is called as in the word list', async ({page}) => {
  await openDemoWithHistory(page);
  await page.evaluate(() => window.__PLAYWRIGHT_UTILS__.setHistoryService({
    listActivityAuthors: () => Promise.resolve([]),
    listActivityChangeTypes: () => Promise.resolve([]),
    projectActivity: (skip: number) => Promise.resolve(skip ? [] : [{
      commitId: 'c', timestamp: '2026-01-01T00:00:00Z', metadata: {extraMetadata: {}},
      changes: [{entity: {index: 0, commitId: 'c', entityId: 's', authoredModelVersion: 1, change: {$type: 'CreateSenseChange', entityId: 's'}}, info: {}}],
    }]),
    loadChangeContext: () => Promise.resolve({
      commitId: 'c', changeIndex: 0, changeName: '', entityType: 'Sense', affectedEntries: [],
      snapshot: {id: 's', entryId: 'e', gloss: {}, definition: {}, semanticDomains: [], exampleSentences: [], pictures: []},
    }),
  } as unknown as IHistoryServiceJsInvokable));
  await page.getByRole('button', {name: 'Activity', exact: true}).click();
  await rows(page).first().click();
  await expect(page.getByTestId('diff-anchor').first()).toHaveText('No gloss');
});

test('a word that nobody has written yet is called as in the word list', async ({page}) => {
  await openDemoWithHistory(page);
  await page.evaluate(() => {
    const {activityCommits} = window as unknown as {activityCommits: {type: string, change: {change: {$type: string}}, info: object}[]};
    const word = {id: 'word', homographNumber: 0};
    for (const [index, entry] of [{...word, hasRecording: true}, {...word, hasPhoto: true}, word].entries()) {
      activityCommits[index].change.change.$type = activityCommits[0].type;
      activityCommits[index].info = {entry};
    }
  });
  await page.getByRole('button', {name: 'Activity', exact: true}).click();
  await expect(rows(page).nth(0)).toContainText(/Created word\s*Recorded word/);
  await expect(rows(page).nth(1)).toContainText(/Created word\s*Photo without a word/);
  await expect(rows(page).nth(2)).toContainText(/Created word\s*Untitled/);
});

test('ticking an author shows only the changes of that person', async ({page}) => {
  await openDemoWithHistory(page);
  await page.evaluate(() => {
    const queries: unknown[] = [];
    Object.assign(window, {authorQueries: queries});
    window.__PLAYWRIGHT_UTILS__.setHistoryService({
      listActivityAuthors: () => Promise.resolve([{authorId: 'ann', authorName: 'Ann', commitCount: 2}, {authorId: 'ben', authorName: 'Ben', commitCount: 1}]),
      listActivityChangeTypes: () => Promise.resolve([]),
      projectActivity: (_skip: number, _take: number, authors?: string[]) => { queries.push(authors ?? 'all'); return Promise.resolve([]); },
    } as unknown as IHistoryServiceJsInvokable);
  });
  const lastQuery = () => page.evaluate(() => (window as unknown as {authorQueries: unknown[]}).authorQueries.at(-1));
  await page.getByRole('button', {name: 'Activity', exact: true}).click();
  await expect.poll(lastQuery).toBe('all');
  await page.getByRole('button', {name: 'All authors'}).click();
  const options = page.getByRole('listbox');
  await expect(options.getByRole('option', {selected: true})).toHaveCount(0);

  await options.getByRole('option', {name: 'Ann'}).click();
  await expect.poll(lastQuery).toEqual(['ann']);
  await options.getByRole('option', {name: 'Ben'}).click();
  await expect.poll(lastQuery).toEqual(['ann', 'ben']);
  await options.getByRole('option', {name: 'All authors'}).click();
  await expect.poll(lastQuery).toBe('all');
  // It was ticked already
  await options.getByRole('option', {name: 'All authors'}).click();
  await options.getByRole('option', {name: 'Ben'}).click();
  await expect.poll(lastQuery).toEqual(['ben']);
});

test('the filter narrows the list by group or type, and pages within it', async ({page}) => {
  await openActivity(page);
  await trigger(page).click();
  await expect(page.getByRole('checkbox', {name: 'Senses'})).toHaveCount(0); // the demo starts in the Lite view
  await expect(page.getByText('Start conversation')).toHaveCount(0);

  await page.getByRole('checkbox', {name: 'Meanings'}).click();
  await expect(page.getByRole('checkbox', {name: 'Meanings'})).toBeChecked();
  await page.keyboard.press('Escape');

  await expect(trigger(page)).toHaveAccessibleName('Activity type: Meanings');
  await expect(rows(page).nth(0)).toContainText('Added meaning');
  await expect(rows(page).nth(1)).toContainText('Added meaning');
  await rows(page).first().hover();
  // 50 commits match, 40 to a page
  await expect(async () => {
    await page.mouse.wheel(0, 4000);
    await expect(page.getByText('Added meaning').last()).toBeVisible();
    expect((await queries(page)).at(-1)).toEqual({skip: 40, types: ['CreateSenseChange', 'jsonPatch:Sense']});
  }).toPass();

  await page.getByRole('button', {name: 'Clear activity type filter'}).click();
  await expect(trigger(page)).toHaveAccessibleName('Activity type');
  await expect(trigger(page)).toBeFocused();
  await expect(rows(page).first()).toContainText('Created word');
  expect((await queries(page)).at(-1)).toEqual({skip: 0, types: undefined});
});

test('changes that arrive while scrolling do not repeat rows', async ({page}) => {
  await openActivity(page);
  // Three new commits push the ones already shown down, into the next page
  await page.evaluate(() => {
    const {activityCommits: commits} = window as unknown as {activityCommits: {commitId: string}[]};
    commits.unshift(...[1, 2, 3].map((i) => ({...commits[0], commitId: `new-${i}`})));
  });
  await rows(page).first().hover();
  await expect(async () => {
    await page.mouse.wheel(0, 4000);
    expect((await queries(page)).at(-1)?.skip).toBeGreaterThanOrEqual(160);
  }).toPass();
  await page.mouse.wheel(0, 20000);

  await expect(rows(page).last()).toContainText('Change from a newer version');
});

test('ticking every group shows everything again', async ({page}) => {
  await openActivity(page);
  await trigger(page).click();
  await page.getByRole('checkbox', {name: 'Words'}).click();
  await expect(page.getByRole('checkbox', {name: 'Words'})).toBeChecked();
  await page.getByRole('checkbox', {name: 'Meanings'}).click();

  await expect(page.getByRole('checkbox', {name: 'Words'})).not.toBeChecked();
  await page.keyboard.press('Escape');
  await expect(trigger(page)).toHaveAccessibleName('Activity type');
  await expect(rows(page).nth(3)).toContainText('Change from a newer version');
});

for (const [device, viewport] of [['desktop', {width: 1280, height: 800}], ['phone', {width: 390, height: 844}]] as const) {
  test(`the history of a word says what it was linked to, on a ${device}`, async ({page}) => {
    await page.setViewportSize(viewport);
    const projectPage = await openDemoWithHistory(page);
    await projectPage.entriesList.entryRows.first().click({button: 'right'});
    await page.getByRole('menuitem', {name: 'History'}).click();

    const dialog = page.getByRole('dialog', {name: 'History'});
    await expect(dialog.getByRole('row')).toHaveCount(2);
    await expect(dialog.getByRole('row').filter({hasText: /blackbird\s*Added component\s*bird/})).toBeVisible();
    await expect(dialog.getByRole('row').filter({hasText: 'Created word'})).toBeVisible();
    // Beside the details, a phone has no room for the names
    expect((await dialog.getByRole('row').first().boundingBox())!.width).toBeGreaterThan(250);
  });
}

test('the first row of a history says what the object was made with, not what it is called today', async ({page}) => {
  const projectPage = await openDemoWithHistory(page);
  await page.evaluate(() => {
    const {activityCommits: [commit]} =
      window as unknown as {activityCommits: {change: object}[]};
    const row = (entityId: string, commitId: string, change: object, info: object) =>
      ({...commit, commitId, entityId, changeIndex: 0, change: {...commit.change, commitId, entityId, change: {entityId, ...change}}, info});
    window.__PLAYWRIGHT_UTILS__.setHistoryService({
      loadChangeContext: (commitId: string) => Promise.resolve({commitId, changeIndex: 0, changeName: '', entityType: 'Unknown', affectedEntries: []}),
      getHistory: (id: string) => Promise.resolve([
        row(id, 'made', {$type: 'CreateEntryChange', lexemeForm: {seh: 'blakbird'}}, {entry: {id, headword: 'blackbird', homographNumber: 0}}),
        row(id, 'edited', {$type: 'jsonPatch:Entry', patchDocument: [{op: 'replace', path: '/LexemeForm/seh', value: 'blackbird'}]}, {entry: {id, headword: 'blackbird', homographNumber: 0}}),
      ]),
    } as unknown as IHistoryServiceJsInvokable);
  });
  await projectPage.entriesList.entryRows.first().click({button: 'right'});
  await page.getByRole('menuitem', {name: 'History'}).click();
  const row = page.getByRole('dialog', {name: 'History'}).getByRole('row');
  await expect(row).toHaveCount(2);
  await expect(row.filter({hasText: 'Created word'})).toContainText('blakbird');
  await expect(row.filter({hasText: 'Created word'})).not.toContainText('blackbird');
});

test.describe('on a phone', () => {
  test.use({viewport: {width: 390, height: 844}});

  test('a long name in the filter leaves its clear button on the screen', async ({page}) => {
    await openDemoWithHistory(page);
    await page.getByRole('button', {name: /sidebar/i}).first().click();
    await page.getByRole('button', {name: 'Activity', exact: true}).click();
    await trigger(page).click();
    await page.getByRole('button', {name: 'Show Words types'}).click();
    await page.getByRole('checkbox', {name: 'Add component', exact: true}).click();
    await page.getByRole('dialog').getByRole('button', {name: 'Done'}).click();

    const clear = page.getByRole('button', {name: 'Clear activity type filter'});
    await expect(clear).toBeInViewport({ratio: 1});
    await clear.click();
    await expect(trigger(page)).toHaveAccessibleName('Activity type');
  });

  test.describe('by tap, without hovering', () => {
    test.use({hasTouch: true});

    test('activity shows when a change was made and synced', async ({page}) => {
      await openDemoWithHistory(page);
      await page.evaluate(() => {
        const {activityCommits: [commit]} = window as unknown as {activityCommits: {timestamp: string, metadata: object}[]};
        commit.timestamp = '2026-01-02T12:34:56Z';
        commit.metadata = {extraMetadata: Object.fromEntries([['SyncDate', '2026-01-03T12:45:07Z']])};
      });
      await page.getByRole('button', {name: /sidebar/i}).first().tap();
      await page.getByRole('button', {name: 'Activity', exact: true}).tap();
      await rows(page).first().tap();
      await expect(page.getByText(/Jan 2, 2026, .*34:56/)).toBeVisible();

      await page.getByRole('button', {name: /^Synced:/}).tap();
      await expect(page.getByText(/Jan 3, 2026, .*45:07/)).toBeVisible();
    });

    test('a comment shows when it was written', async ({page}) => {
      const projectPage = await openDemoWithHistory(page);
      const {entryId, headword} = await projectPage.api.getEntryWithEnglishGloss();
      await page.evaluate(async (subjectId) => {
        const {demoApi, setWrite} = window.__PLAYWRIGHT_UTILS__;
        const features = demoApi.supportedFeatures.bind(demoApi);
        demoApi.supportedFeatures = async () => ({...await features(), comments: true});
        const at = {createdAt: '2026-01-04T12:34:00Z', updatedAt: '2026-01-04T12:34:00Z'};
        await demoApi.createCommentThread(
          {id: 'thread', subjectId, subjectType: 'Entry', status: 'Open', ...at} as ICommentThread,
          {id: 'comment', commentThreadId: 'thread', text: 'Is this right?', authorName: 'Example', ...at});
        await setWrite(true); // refetches the features
      }, entryId);
      await projectPage.entriesList.filterByText(headword);
      await projectPage.entriesList.entryRows.filter({hasText: headword}).first().tap();
      await page.locator('button').filter({has: page.locator('.i-mdi-comment-text-outline')}).first().tap();
      const article = page.getByRole('article').filter({hasText: 'Is this right?'});
      await page.getByRole('button', {name: /Is this right\?/}).tap();
      await article.getByRole('button', {name: / ago$/}).tap();
      await expect(page.getByText(/Jan 4, 2026, .*:34/)).toBeVisible();
    });
  });
});

test('a text in a custom field is shown with what was written', async ({page}) => {
  await openDemoWithHistory(page);
  await page.evaluate(() => {
    const commits = (window as unknown as {activityCommits: {change: {change: object}, info: object}[]}).activityCommits;
    const text = {spans: [{text: 'told by the chief', ws: 'en'}]};
    Object.assign(commits[0].change.change, {$type: 'SetCustomFieldText:Entry', fieldId: 'elder', ws: 'en', text});
    commits[0].info = {...commits[0].info, target: {text: 'Elder', homographNumber: 0}};
  });
  await page.getByRole('button', {name: 'Activity', exact: true}).click();
  await expect(rows(page).first()).toContainText(/Set Elder\s*\(Eng\)\s*to\s*told by the chief/);
});
