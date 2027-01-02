import {expect, test, type Page} from '@playwright/test';
import type {IHistoryServiceJsInvokable} from '$lib/dotnet-types/generated-types/FwLiteShared/Services/IHistoryServiceJsInvokable';
import type {ActivitySort} from '$lib/dotnet-types';
import {DemoProjectPage} from './demo-project.page';

type Commit = {id: string; extraMetadata?: Record<string, string>; changes: {$type: string; entityId: string; info?: object; context?: object}[]};

const nyumba = {id: 'stays', headword: 'nyumba', homographNumber: 0};
const numba = {id: 'goes', headword: 'numba', homographNumber: 0};
const mergeInfo = {entry: numba, target: {text: 'nyumba', homographNumber: 0}};

function entry(id: string, headword: string, more: object = {}) {
  return {
    id, lexemeForm: {seh: headword}, citationForm: {}, literalMeaning: {}, note: {}, morphType: 'Stem', homographNumber: 0,
    senses: [], components: [], complexForms: [], variantOf: [], variants: [], complexFormTypes: [], publishIn: [], ...more,
  };
}
const deletedAt = '2026-01-01T00:00:00Z';

/** The demo has no history, so this answers for the backend. The merge is on the second page, and "Undo merge" adds a commit. */
async function openActivity(page: Page, merge: Commit) {
  await new DemoProjectPage(page).goto();
  await page.evaluate(async (merge) => {
    const {demoApi, setHistoryService, setWrite} = window.__PLAYWRIGHT_UTILS__;
    const features = demoApi.supportedFeatures.bind(demoApi);
    demoApi.supportedFeatures = async () => ({...await features(), history: true, undoMergeEntries: true});
    let merged = true;
    demoApi.getMergeCommit = () => Promise.resolve(merged ? 'merge' : undefined);
    demoApi.undoMergeEntries = () => { merged = false; return Promise.resolve([]); };
    const commit = ({id, changes, extraMetadata = {}}: Commit) => ({
      commitId: id, changeName: id, timestamp: new Date().toISOString(), metadata: {authorId: 'ben', authorName: 'Ben', extraMetadata},
      changes: changes.map(({$type, entityId, info = {}}, index) => ({info, entity: {index, commitId: id, entityId, authoredModelVersion: 1, change: {$type, entityId}}})),
    });
    const older = Array.from({length: 45}, (_, i) => commit({id: `older-${i}`, changes: []}));
    setHistoryService({
      listActivityAuthors: () => Promise.resolve([]),
      listActivityChangeTypes: () => Promise.resolve([]),
      projectActivity: (skip: number, take: number, _authors: unknown, _types: unknown, sort: ActivitySort) => {
        const undo = merged ? [] : [commit({id: 'undo', changes: [{$type: 'UndoMerge:Entry', entityId: 'goes', info: merge.changes[0].info}]})];
        const all = sort === 'OldestFirst' as ActivitySort ? [...older, commit(merge), ...undo] : [...undo, ...older, commit(merge)];
        return Promise.resolve(all.slice(skip, skip + take));
      },
      loadChangeContext: (commitId: string, changeIndex: number) => Promise.resolve({
        commitId, changeIndex, changeName: 'Merge entry', entityType: 'Entry', affectedEntries: [], ...merge.changes[changeIndex]?.context,
      }),
    } as unknown as IHistoryServiceJsInvokable);
    await setWrite(true); // refetches the features
    history.pushState({}, '', '/testing/project-view/activity');
    window.dispatchEvent(new PopStateEvent('popstate'));
  }, merge);
}

async function openRow(page: Page, text: string | RegExp) {
  const row = page.getByRole('row').filter({hasText: text});
  await expect(async () => {
    await page.getByRole('row').last().hover();
    await page.mouse.wheel(0, 2000);
    await expect(row).toBeVisible({timeout: 200});
  }).toPass();
  await row.click();
  return row;
}

const merge: Commit = {id: 'merge', changes: [{
  $type: 'Merge:Entry', entityId: 'goes', info: mergeInfo, context: {
    previousSnapshot: entry('goes', 'numba'),
    snapshot: entry('goes', 'numba', {deletedAt}),
    others: [{
      commitId: 'merge', changeIndex: 0, changeName: 'Merge entry', entityType: 'Entry', affectedEntries: [entry('stays', 'nyumba')],
      previousSnapshot: entry('stays', 'nyumba'),
      snapshot: entry('stays', 'nyumba', {literalMeaning: {en: {spans: [{text: 'a place to live', ws: 'en'}]}}}),
    }],
  },
}]};

for (const sort of ['newest', 'oldest']) {
  test(`undoing a merge adds its undo to the list at once, ${sort} first`, async ({page}) => {
    await openActivity(page, merge);
    if (sort === 'oldest') {
      await page.getByRole('button', {name: 'Newest first'}).click();
      await page.getByRole('menuitem', {name: 'Oldest first', exact: true}).click();
    }
    const row = await openRow(page, 'Merged numba into nyumba');
    await page.getByRole('button', {name: 'Undo merge'}).click();

    await expect(page.getByText('The merge was undone')).toBeVisible();
    await expect(page.getByText('Merged', {exact: true})).toBeVisible();
    await expect(row).toHaveAttribute('aria-selected', 'true');
    await page.getByRole('row').last().hover();
    await page.mouse.wheel(0, sort === 'newest' ? -9999 : 9999);
    await expect(page.getByRole('row')[sort === 'newest' ? 'first' : 'last']()).toContainText('Undid the merge of numba into nyumba');
  });
}

test('a merge shows the word that went as merged, not deleted, and the texts that the other one got', async ({page}) => {
  await openActivity(page, merge);
  await openRow(page, 'Merged numba into nyumba');

  await expect(page.getByText('Merged', {exact: true})).toBeVisible();
  await expect(page.getByText('Deleted', {exact: true})).toBeHidden();
  await expect(page.getByTestId('change-other')).toHaveCount(1);
  await expect(page.getByTestId('change-other')).toContainText('nyumba');
  await expect(page.getByTestId('change-other')).toContainText('a place to live');
  await expect(page.getByTestId('change-had-no-effect')).toBeHidden();
});

test('a merge that did nothing says so, in the list and beside the change', async ({page}) => {
  await openActivity(page, {id: 'nothing', changes: [{
    $type: 'Merge:Entry', entityId: 'goes', info: {...mergeInfo, hadNoEffect: true},
    context: {previousSnapshot: entry('goes', 'numba'), snapshot: entry('goes', 'numba'), hadNoEffect: true},
  }]});
  await openRow(page, /Not merged: numba into nyumba/);

  await expect(page.getByTestId('change-had-no-effect')).toContainText('These two were not merged. Somebody else');
  await expect(page.getByText('Merged', {exact: true})).toBeHidden();
  await expect(page.getByRole('button', {name: 'Undo merge'})).toBeHidden();
});

for (const {$type, text} of [
  {$type: 'AddVariantChange', text: /numba\s*Not linked as a variant of nyumba/},
  {$type: 'AddEntryComponentChange', text: /numba\s*Component not added: nyumba/},
]) {
  test(`${$type} that did nothing says so, in the list and beside the change`, async ({page}) => {
    await openActivity(page, {id: 'nothing', changes: [{$type, entityId: 'link', info: {...mergeInfo, hadNoEffect: true}, context: {hadNoEffect: true}}]});
    await openRow(page, text);

    await expect(page.getByTestId('change-had-no-effect')).toContainText('This link was not added. Somebody else');
  });
}

test('a meaning that was moved says from which word, if that is known', async ({page}) => {
  const change = {$type: 'MoveSenseToEntryChange', entityId: 'sense'};
  await openActivity(page, {id: 'moved', changes: [{...change, info: {...mergeInfo, sense: {label: 'house'}}}]});
  await openRow(page, /numba\s*›\s*house\s*Moved from nyumba/);
});

for (const {of, info, note} of [
  {of: 'one word', info: {entry: nyumba, keptFrom: numba}, note: 'Text kept automatically after merging “numba”'},
  {of: 'one of several words', info: {entry: nyumba}, note: 'Text kept automatically after a merge'},
]) {
  test(`a text that the app kept from ${of} says so, in the list and beside the change`, async ({page}) => {
    // eslint-disable-next-line @typescript-eslint/naming-convention -- as it is stored
    await openActivity(page, {id: 'kept', extraMetadata: {TakenAlong: 'true'}, changes: [{
      $type: 'jsonPatch:Entry', entityId: 'stays', info, context: {previousSnapshot: entry('stays', 'nyumba'), snapshot: entry('stays', 'nyumba')},
    }]});
    const row = await openRow(page, 'nyumba');

    await expect(row).toContainText('Ben');
    await expect(row).toContainText(note);
    await expect(page.getByTestId('kept-after-merge')).toHaveText([note, note]);
    await expect(page.getByRole('row', {name: note})).toBeVisible();
    // The arrow only repeats it
    await expect(page.getByTestId('kept-after-merge').getByRole('img')).toHaveCount(0);
  });
}

test('a delete shows the word that it brought back', async ({page}) => {
  await openActivity(page, {id: 'delete', changes: [{
    $type: 'DeleteWithMerged:Entry', entityId: 'stays', info: {entry: nyumba}, context: {
      previousSnapshot: entry('stays', 'nyumba'), snapshot: entry('stays', 'nyumba', {deletedAt}),
      others: [{
        commitId: 'delete', changeIndex: 0, changeName: 'Delete entry', entityType: 'Entry', affectedEntries: [entry('goes', 'numba')],
        previousSnapshot: entry('goes', 'numba', {deletedAt}), snapshot: entry('goes', 'numba'),
      }],
    },
  }]});
  await openRow(page, /Deleted word\s*nyumba\s*\(with what was merged into it\)/);

  const other = page.getByTestId('change-other');
  await expect(other).toContainText('The person who deleted that one did not know about the merge, so this word is back.');
  await expect(other).toContainText('numba');
  await expect(other.getByText('Restored', {exact: true})).toBeVisible();
});

test('the history of a word shows the undo of a merge at once', async ({page}) => {
  const projectPage = new DemoProjectPage(page);
  await projectPage.goto();
  const {entryId, headword} = await projectPage.api.getEntryWithEnglishGloss();
  await page.evaluate(async ({id, info}) => {
    const {demoApi, setHistoryService, setWrite} = window.__PLAYWRIGHT_UTILS__;
    const features = demoApi.supportedFeatures.bind(demoApi);
    demoApi.supportedFeatures = async () => ({...await features(), history: true, undoMergeEntries: true});
    let merged = true;
    demoApi.getMergeCommit = () => Promise.resolve(merged ? 'merge' : undefined);
    demoApi.undoMergeEntries = () => { merged = false; return Promise.resolve([]); };
    const line = (commitId: string, $type: string) => ({
      commitId, entityId: id, changeIndex: 0, changeName: commitId, timestamp: new Date().toISOString(),
      metadata: {extraMetadata: {}}, info, change: {commitId, entityId: 'goes', index: 0, authoredModelVersion: 1, change: {$type, entityId: 'goes'}},
    });
    setHistoryService({
      getHistory: () => Promise.resolve([line('merge', 'Merge:Entry'), ...merged ? [] : [line('undo', 'UndoMerge:Entry')]]),
      loadChangeContext: (commitId: string, changeIndex: number) =>
        Promise.resolve({commitId, changeIndex, changeName: 'Merge entry', entityType: 'Entry', affectedEntries: []}),
      getVersionRestores: () => Promise.resolve({}),
      getDeletedParts: () => Promise.resolve({senses: [], exampleSentences: []}),
    } as unknown as IHistoryServiceJsInvokable);
    await setWrite(true);
  }, {id: entryId, info: mergeInfo});
  await projectPage.selectEntryByFilter(headword);
  await page.getByRole('button', {name: 'More options'}).click();
  await page.getByRole('menuitem', {name: 'History'}).click();

  const dialog = page.getByRole('dialog', {name: 'History'});
  await expect(dialog.getByRole('row')).toHaveCount(1);
  await dialog.getByRole('button', {name: 'Undo merge'}).click();
  await expect(page.getByText('The merge was undone')).toBeVisible();
  await expect(dialog.getByRole('row')).toHaveCount(2);
  await expect(dialog.getByRole('row').first()).toContainText('Undid the merge of numba into nyumba');
  await expect(dialog.getByRole('row').first()).toHaveAttribute('aria-selected', 'true');
  await expect(dialog.getByRole('row').first()).toBeFocused();
});
