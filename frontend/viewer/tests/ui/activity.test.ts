import {expect, test, type Page} from '@playwright/test';
import type {ActivitySort} from '$lib/dotnet-types';
import type {ICommentThread} from '$lib/dotnet-types/generated-types/MiniLcm/Models/ICommentThread';
import type {IHistoryServiceJsInvokable} from '$lib/dotnet-types/generated-types/FwLiteShared/Services/IHistoryServiceJsInvokable';
import {DemoProjectPage} from './demo-project.page';

const entry = {id: 'blackbird', headword: 'blackbird', homographNumber: 0};
const link = {
  type: 'AddEntryComponentChange',
  info: {entry, target: {text: 'bird', homographNumber: 0}},
};

// The demo has no history, so this answers for the backend. Pages hold what the query asks for, in order.
async function openDemoWithHistory(page: Page) {
  const projectPage = new DemoProjectPage(page);
  await projectPage.goto();
  await page.evaluate(async ({entry, link}) => {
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
    } as unknown as IHistoryServiceJsInvokable);
    await setWrite(true); // refetches the features
  }, {entry, link});
  return projectPage;
}

async function openActivity(page: Page) {
  await openDemoWithHistory(page);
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

for (const sort of ['newest', 'oldest'] as const) {
  test(`undoing a merge adds its undo to the list at once, ${sort} first, and the merged meaning is not called deleted`, async ({page}) => {
    await new DemoProjectPage(page).goto();
    await page.evaluate(async () => {
      const {demoApi, setHistoryService, setWrite} = window.__PLAYWRIGHT_UTILS__;
      const features = demoApi.supportedFeatures.bind(demoApi);
      demoApi.supportedFeatures = async () => ({...await features(), history: true, undoMergeEntries: true});
      let merged = true;
      demoApi.getMergeCommit = () => Promise.resolve(merged ? 'merge' : undefined);
      demoApi.undoMergeEntries = () => { merged = false; return Promise.resolve([]); };
      const info = {entry: {id: 'stays', headword: 'nyumba', homographNumber: 0}, target: {text: 'numba', homographNumber: 0}};
      const change = (index: number, entityId: string, type: string) => ({info, entity: {index, commitId: 'merge', entityId, authoredModelVersion: 1, change: {$type: type, entityId}}});
      const commit = (commitId: string, changeName: string, changes: unknown[]) => ({commitId, changeName, changes, timestamp: new Date().toISOString(), metadata: {extraMetadata: {}}});
      const merge = commit('merge', 'Merge', [change(0, 'sense', 'Merge:Sense'), change(1, 'goes', 'Merge:Entry'), change(2, 'stays', 'TakeMerged:Entry')]);
      const older = Array.from({length: 45}, (_, i) => commit(`older-${i}`, '', []));
      const sense = {id: 'sense', entryId: 'stays', gloss: {en: 'house'}, definition: {}, semanticDomains: [], exampleSentences: [], pictures: []};
      setHistoryService({
        listActivityAuthors: () => Promise.resolve([]),
        listActivityChangeTypes: () => Promise.resolve([]),
        projectActivity: (skip: number, take: number, _authors: unknown, _types: unknown, sort: ActivitySort) => {
          const undo = merged ? [] : [commit('undo', '', [change(0, 'goes', 'undo')])];
          // It is on the second page
          return Promise.resolve((sort === 'OldestFirst' as ActivitySort ? [...older, merge, ...undo] : [...undo, ...older, merge]).slice(skip, skip + take));
        },
        loadChangeContext: (_: string, changeIndex: number) => Promise.resolve(changeIndex
          ? {commitId: 'merge', changeIndex, changeName: 'Merge entry', entityType: 'Unknown', affectedEntries: []}
          : {commitId: 'merge', changeIndex, changeName: 'Merge sense', entityType: 'Sense', affectedEntries: [], previousSnapshot: sense, snapshot: {...sense, deletedAt: '2026-01-01T00:00:00Z'}}),
      } as unknown as IHistoryServiceJsInvokable);
      await setWrite(true); // refetches the features
      history.pushState({}, '', '/testing/project-view/activity');
      window.dispatchEvent(new PopStateEvent('popstate'));
    });
    if (sort === 'oldest') {
      await page.getByRole('button', {name: 'Newest first'}).click();
      await page.getByRole('menuitem', {name: 'Oldest first', exact: true}).click();
    }
    const row = page.getByRole('row').filter({hasText: 'Merged numba into nyumba'});
    await expect(async () => {
      await page.getByRole('row').last().hover();
      await page.mouse.wheel(0, 2000);
      await expect(row).toBeVisible({timeout: 200});
    }).toPass();
    await row.click();
    await expect(page.getByText('Merged', {exact: true})).toBeVisible();
    await expect(page.getByText('Deleted', {exact: true})).toBeHidden();

    await page.getByRole('button', {name: 'Undo merge'}).click();
    // The undo (here a change with a made-up type) is on top or at the end, and the merge is still open
    await expect(page.getByText('The merge was undone')).toBeVisible();
    await expect(page.getByText('Merged', {exact: true})).toBeVisible();
    await expect(row).toHaveAttribute('aria-selected', 'true');
    await page.getByRole('row').last().hover();
    await page.mouse.wheel(0, sort === 'newest' ? -9999 : 9999);
    await expect(page.getByRole('row')[sort === 'newest' ? 'first' : 'last']()).toContainText('Change from a newer version');
  });
}
