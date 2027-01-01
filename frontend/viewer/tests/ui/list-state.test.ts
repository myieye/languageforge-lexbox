import {expect, test, type Page} from '@playwright/test';

import type {IEntry, IFilterQueryOptions} from '$lib/dotnet-types';
import {MorphTypeKind} from '$lib/dotnet-types/generated-types/MiniLcm/Models/MorphTypeKind';
import {DemoProjectPage} from './demo-project.page';

const PHONE = {width: 375, height: 740};

let projectPage: DemoProjectPage;
let page: Page;

test.beforeEach(async ({page: testPage}) => {
  page = testPage;
  projectPage = new DemoProjectPage(page);
  await projectPage.goto();
});

/** The demo has no comments. The unread count is what makes the toolbar offer its filter. */
async function enableComments(): Promise<void> {
  await page.evaluate(async () => {
    const utils = window.__PLAYWRIGHT_UTILS__;
    const supportedFeatures = utils.demoApi.supportedFeatures.bind(utils.demoApi);
    Object.assign(utils.demoApi, {
      supportedFeatures: async () => ({...await supportedFeatures(), comments: true, commentWrite: true}),
      countUnreadComments: () => Promise.resolve(3),
    });
    await utils.setWrite(true);
  });
}

async function addUnreadComments(entryIds: string[]): Promise<void> {
  await page.evaluate(async (entryIds) => {
    const api = window.__PLAYWRIGHT_UTILS__.demoApi;
    const now = new Date().toISOString();
    for (const entryId of entryIds) {
      const [threadId, commentId] = [crypto.randomUUID(), crypto.randomUUID()];
      await api.createCommentThread(
        {id: threadId, subjectId: entryId, subjectType: 'Entry' as never, status: 'Open' as never, authorId: 'someone', createdAt: now, updatedAt: now},
        {id: commentId, commentThreadId: threadId, text: 'about it', authorId: 'someone', authorName: 'Someone', createdAt: now, updatedAt: now});
      await api.markCommentsUnread([commentId]);
    }
  }, entryIds);
}

/**
 * Leaves the demo page for the one the app uses, which is on screen before its project is open.
 * The demo's data stands in for the backend. Opening it again reads the saved state, as a reload does.
 */
async function openLikeTheApp({type = 'project', empty = false}: {type?: 'project' | 'fwdata', empty?: boolean} = {}): Promise<void> {
  await page.evaluate(() => {
    const api = window.__PLAYWRIGHT_UTILS__.demoApi as unknown as Record<string, (...args: unknown[]) => unknown>;
    class FakeDotNetObject {
      invokeMethodAsync(method: string, ...args: unknown[]) {
        return api[method[0].toLowerCase() + method.slice(1)](...args);
      }
    }
    const open = async (code: string) => {
      await new Promise(resolve => setTimeout(resolve, 300));
      return {miniLcm: new FakeDotNetObject(), projectData: {name: code, code, id: code, clientId: code, role: 'Editor', lastUserId: 'me'}};
    };
    window.lexbox.ServiceProvider.setService('ProjectServicesProvider' as never, {
      openCrdtProject: open, openFwDataProject: open,
    } as never);
  });
  await goTo('/project/another/nowhere');
  await expect(projectPage.entriesList.table).toHaveCount(0);
  await goTo(`/${type}/stand-in/browse`);
  await expect(empty ? projectPage.entriesList.table : headwords().first()).toBeVisible();
}

/** A page load would lose the demo's data. */
async function goTo(url: string): Promise<void> {
  await page.evaluate(target => {
    history.pushState({}, '', target);
    window.dispatchEvent(new PopStateEvent('popstate'));
  }, url);
}

/** The demo ignores the morph type filter, which the backends apply. */
async function applyMorphTypeFilter(): Promise<void> {
  await page.evaluate(() => {
    const api = window.__PLAYWRIGHT_UTILS__.demoApi as unknown as {getFilteredEntries: (query?: string, options?: IFilterQueryOptions) => IEntry[]};
    const filtered = api.getFilteredEntries.bind(api);
    api.getFilteredEntries = (query, options) => {
      const kinds = [...(options?.filter?.gridifyFilter ?? '').matchAll(/MorphType=(\w+)/g)].map(match => match[1]);
      return filtered(query, options).filter(entry => !kinds.length || kinds.includes(entry.morphType));
    };
  });
}

async function createWords(prefix: string, count: number): Promise<string[]> {
  const ids: string[] = [];
  for (let i = 1; i <= count; i++) ids.push((await projectPage.api.createEntryWithForms({seh: `${prefix}${i}`})).id);
  return ids;
}

async function filterMissing(label: string): Promise<void> {
  await page.getByRole('button', {name: 'Toggle filters'}).click();
  await page.getByRole('button', {name: 'Words missing...'}).click();
  await page.getByRole('option', {name: label}).click();
  await page.keyboard.press('Escape');
}

// Phone or desktop is decided when the view opens.
async function openOnPhone(): Promise<void> {
  await page.setViewportSize(PHONE);
  await projectPage.goto();
}

function resultsLine() { return page.getByTestId('results-line'); }
function headwords() { return projectPage.entriesList.entryRows.filter({hasNotText: 'Add to dictionary'}).locator('h2'); }
function openHeadword(text: string) { return page.locator('header h2').filter({hasText: text}); }
function nextWord() { return page.getByRole('button', {name: 'Next word'}); }
function previousWord() { return page.getByRole('button', {name: 'Previous word'}); }
function listSearch() { return projectPage.entriesList.searchInput; }

test.describe('Words hidden by a filter', () => {
  test('a suffix the view hides is announced, and Show all brings it back', async () => {
    await applyMorphTypeFilter();
    await projectPage.api.createEntryWithForms({seh: 'qhidden'}, MorphTypeKind.Suffix);
    const status = projectPage.entriesList.table.getByRole('status');

    await listSearch().fill('qhidden');
    await expect(status).toContainText('No words found');
    await expect(status).toContainText('1 hidden by this view.');
    await status.getByRole('button', {name: 'Show all'}).click();
    await expect(headwords()).toHaveCount(1);
    await expect(listSearch()).toHaveValue('qhidden');
    await expect(resultsLine()).toHaveText('1 word');

    await listSearch().fill('');
    await expect(resultsLine()).toHaveCount(0);
  });

  test('a longer list says how many words it shows and how many the user\'s filter hides', async () => {
    await applyMorphTypeFilter();
    await createWords('qcount', 3);
    await projectPage.api.createEntryWithForms({seh: 'qcount4'}, MorphTypeKind.Suffix);
    await listSearch().fill('qcount');
    await expect(resultsLine()).toContainText(/3 words\s*·\s*1 hidden by this view\./);
    const [first] = await headwords().allTextContents();
    await page.evaluate(async (hw) => {
      const api = window.__PLAYWRIGHT_UTILS__.demoApi;
      const [entry] = await api.searchEntries(hw, {offset: 0, count: 1} as never);
      await api.createSense(entry.id, {id: crypto.randomUUID(), entryId: entry.id, gloss: {en: 'x'}, definition: {}, semanticDomains: [], exampleSentences: [], pictures: []});
    }, first);

    await filterMissing('Meanings');
    await expect(headwords()).toHaveCount(2);
    await expect(resultsLine()).toContainText(/2 words\s*·\s*1 hidden by filters\./);
    await resultsLine().getByRole('button', {name: 'Clear filters'}).click();
    await expect(headwords()).toHaveCount(3);
    await expect(resultsLine()).toContainText(/3 words\s*·\s*1 hidden by this view\./);
    await expect(listSearch()).toHaveValue('qcount');
  });

  test('Clear filters brings back as many as it said, also after Show all', async () => {
    await applyMorphTypeFilter();
    await projectPage.api.createEntryWithForms({seh: 'qpromise1'}, MorphTypeKind.Suffix);
    await projectPage.api.createEntryWithForms({seh: 'qpromise2'});
    await listSearch().fill('qpromise');
    await expect(resultsLine()).toContainText(/1 word\s*·\s*1 hidden by this view\./);
    await resultsLine().getByRole('button', {name: 'Show all'}).click();
    await expect(headwords()).toHaveCount(2);
    // unticks this group, which leaves the affixes
    await page.getByRole('button', {name: 'Toggle filters'}).click();
    await page.getByRole('button', {name: 'Any morph type'}).click();
    await page.getByRole('option', {name: 'Words and phrases'}).click();
    await page.keyboard.press('Escape');
    await page.keyboard.press('Escape');
    await expect(headwords()).toHaveCount(1);
    await expect(resultsLine()).toContainText(/1 word\s*·\s*1 hidden by filters\./);
    await resultsLine().getByRole('button', {name: 'Clear filters'}).click();
    await expect(headwords()).toHaveCount(2);
  });

  test('without results, Clear filters goes only once it is known to bring nothing back', async () => {
    await filterMissing('Meanings');
    // Holds the counts without the user's filter, which say how many it hides
    await page.evaluate(() => {
      const api = window.__PLAYWRIGHT_UTILS__.demoApi;
      const countEntries = api.countEntries.bind(api);
      const answered = new Promise(resolve => window.addEventListener('answer-counts', resolve, {once: true}));
      api.countEntries = async (query, options) => {
        if (!options?.filter?.gridifyFilter?.includes('Senses=null')) {
          await answered;
          if (query === 'qfails') throw new Error('Not counted');
        }
        return countEntries(query, options);
      };
    });
    const status = projectPage.entriesList.table.getByRole('status');
    await listSearch().fill('qnothing');
    await expect(status).toContainText('No words found');
    await page.waitForTimeout(500);
    await expect(status).toContainText('Filters are on.');

    await page.evaluate(() => void window.dispatchEvent(new Event('answer-counts')));
    await expect(status).toHaveText('No words found');

    await listSearch().fill('qfails');
    await expect(status).toContainText('Filters are on.');
    await page.waitForTimeout(500);
    await status.getByRole('button', {name: 'Clear filters'}).click();
    await expect(status).toHaveText('No words found');
  });

  test('without results, Clear filters stays when it uncovers a word that the view hides', async () => {
    await applyMorphTypeFilter();
    await projectPage.api.createEntryWithForms({seh: 'qtwice'}, MorphTypeKind.Suffix);
    await filterMissing('Meanings');
    const status = projectPage.entriesList.table.getByRole('status');
    await listSearch().fill('qtwice');
    await expect(status).toContainText('Filters are on.');
    await page.waitForTimeout(500);
    await status.getByRole('button', {name: 'Clear filters'}).click();
    await expect(status).toContainText('1 hidden by this view.');
    await status.getByRole('button', {name: 'Show all'}).click();
    await expect(headwords()).toHaveText(['-qtwice']);
  });

  test('an active filter is named in the words of the view', async () => {
    await filterMissing('Meanings');
    await expect(page.getByTestId('active-filters').getByRole('button')).toHaveText(['Missing: Meanings']);
  });

  test('the active filters are named, and each can be removed by itself', async () => {
    const active = page.getByTestId('active-filters');
    const names = active.getByRole('button');
    await expect(active).toHaveCount(0);
    await filterMissing('Pictures');
    await expect(names).toHaveText(['Missing: Pictures']);

    await page.getByRole('button', {name: 'Toggle filters'}).click();
    await page.getByPlaceholder('Filter for...').fill('a');
    // an affix group on top of the view's own choice
    await page.getByRole('button', {name: 'Words and phrases'}).click();
    await page.getByRole('option', {name: 'Affixes'}).click();
    await page.getByRole('option', {name: 'Words and phrases'}).click();
    await page.keyboard.press('Escape');
    await page.keyboard.press('Escape');
    await expect(names).toHaveText(['Affixes', 'Missing: Pictures', 'Word: Contains “a”']);

    await names.nth(1).press('Enter');
    await expect(names).toHaveText(['Affixes', 'Word: Contains “a”']);
    await expect(page.getByRole('button', {name: 'Remove filter: Word: Contains “a”'})).toBeFocused();
    await page.keyboard.press('Enter');
    await expect(page.getByRole('button', {name: 'Remove filter: Affixes'})).toBeFocused();
    await page.keyboard.press('Enter');
    await expect(active).toHaveCount(0);
    await expect(page.getByRole('button', {name: 'Toggle filters'})).toBeFocused();
    await expect(page.getByRole('button', {name: 'Toggle filters'}).locator('.i-mdi-filter-outline')).toBeVisible();
    // every filter is off, the view's own choice too, as after Clear filters
    await page.getByRole('button', {name: 'Toggle filters'}).click();
    await expect(page.getByRole('button', {name: 'Any morph type'})).toBeVisible();
  });

  test('no kind of filter is left out of the names', async () => {
    await openLikeTheApp();
    const names = await page.evaluate(async () => {
      const {demoApi} = window.__PLAYWRIGHT_UTILS__;
      const [[semanticDomain], [partOfSpeech], [publication]] = await Promise.all([
        demoApi.getSemanticDomains(), demoApi.getPartsOfSpeech(), demoApi.getPublications()]);
      const filters = {includeSubDomains: true, field: 'senses.gloss', fieldOp: 'equals', fieldText: 'a', missing: 'examples', comments: 'unread', needsReview: true,
        morphTypes: {base: 'FwLite', filter: ['Suffix']}};
      sessionStorage.setItem('browse-state:crdt:stand-in', JSON.stringify({query: {search: '', moreFields: false, filters},
        itemIds: {semanticDomain: semanticDomain.id, partOfSpeech: partOfSpeech.id, publication: publication.id}, selectedId: ''}));
      return [`${semanticDomain.code} ${semanticDomain.name.en} and subdomains`, partOfSpeech.name.en, publication.name.en];
    });
    await openLikeTheApp({empty: true});
    await expect(page.getByTestId('active-filters').getByRole('button'))
      .toHaveText(['suffix', ...names, 'Missing: Example sentences', 'With unread comments', 'To review', 'Gloss: Equals “a”']);
  });

  test('a filter for empty fields names the languages that it looks at', async () => {
    await page.getByRole('button', {name: 'Toggle filters'}).click();
    await page.getByRole('button', {name: 'Word', exact: true}).click();
    await page.getByRole('option', {name: 'Gloss'}).click();
    await expect(page.getByRole('button', {name: 'Any writing system'})).toBeVisible();
    await page.getByRole('button', {name: 'Contains'}).click();
    await page.getByRole('option', {name: 'Is empty', exact: false}).first().click();
    await page.getByRole('button', {name: 'All writing systems'}).click();
    await page.getByRole('option', {name: /\(pt\)/}).click();
    await page.keyboard.press('Escape');
    await page.keyboard.press('Escape');
    await expect(page.getByTestId('active-filters').getByRole('button')).toHaveText([/^Gloss \(.*Eng.*\): Is empty in a meaning$/]);
    await expect(page.getByTestId('active-filters')).not.toContainText('Por');
  });

  test('another sort order leaves the line in place', async () => {
    await applyMorphTypeFilter();
    await createWords('qsort', 2);
    await projectPage.api.createEntryWithForms({seh: 'qsort3'}, MorphTypeKind.Suffix);
    await listSearch().fill('qsort');
    await expect(resultsLine()).toContainText(/^\s*2 words\s*·\s*1 hidden by this view\./);
    await resultsLine().evaluate(line => {
      const changes = window as unknown as {lineTexts: string[]};
      changes.lineTexts = [];
      new MutationObserver(() => changes.lineTexts.push(line.textContent ?? '')).observe(line, {childList: true, subtree: true, characterData: true});
    });
    await page.getByTestId('sort-menu-trigger').click();
    await page.getByText('Word Z-A').click();
    await expect(headwords()).toHaveText(['qsort2', 'qsort1']);
    await page.waitForTimeout(500);
    expect(await page.evaluate(() => (window as unknown as {lineTexts: string[]}).lineTexts)).toEqual([]);
  });

  test('Pictures is one of the things a word can miss', async () => {
    await filterMissing('Pictures');
    await page.getByRole('button', {name: 'Toggle filters'}).click();
    await expect(page.getByRole('button', {name: 'Missing: Pictures', exact: true})).toBeVisible();
  });
});

test.describe('The list is as it was left', () => {
  async function setUp(): Promise<void> {
    await createWords('qkept', 3);
    await listSearch().fill('qkept');
    await filterMissing('Meanings');
    await page.getByTestId('sort-menu-trigger').click();
    await page.getByText('Word Z-A').click(); // a menu on desktop, a drawer on a phone
    await expect(headwords()).toHaveText(['qkept3', 'qkept2', 'qkept1']);
    await headwords().nth(1).click();
    await expect(openHeadword('qkept2')).toBeVisible();
  }

  async function expectKept(): Promise<void> {
    await expect(listSearch()).toHaveValue('qkept');
    await expect(page.getByTestId('sort-menu-trigger')).toHaveAccessibleName('Word Z-A');
    await expect(page.getByRole('button', {name: 'Toggle filters'}).locator('.i-mdi-filter')).toBeVisible();
  }

  test('after a trip to another page', async () => {
    await setUp();
    await page.getByRole('button', {name: 'Dashboard'}).click();
    await expect(projectPage.entriesList.table).toHaveCount(0);
    await page.getByRole('button', {name: 'Browse'}).click();

    await expectKept();
    await expect(headwords()).toHaveText(['qkept3', 'qkept2', 'qkept1']);
    await expect(projectPage.entriesList.selectedEntry).toContainText('qkept2');
    await expect(openHeadword('qkept2')).toBeVisible();
    // Restored text must not come back selected, or the next key would replace it.
    expect(await listSearch().evaluate((input: HTMLInputElement) =>
      document.activeElement !== input || input.selectionStart === input.selectionEnd)).toBe(true);

    await test.step('Back goes to the page before, not through the restored selection', async () => {
      await page.goBack();
      await expect(projectPage.entriesList.table).toHaveCount(0);
    });
  });

  test('after a reload', async () => {
    await setUp();
    // the demo's entries are gone after a reload, the state is not
    await page.reload();
    await expect(listSearch()).toBeVisible();
    await expectKept();
  });

  test('when the project opens only after the list is on screen', async () => {
    await openLikeTheApp();
    await setUp();
    await openLikeTheApp();
    await expectKept();
    await expect(headwords()).toHaveText(['qkept3', 'qkept2', 'qkept1']);
    await expect(openHeadword('qkept2')).toBeVisible();
    await page.waitForTimeout(500); // the check for a deleted word is in by now
    await expect(projectPage.entriesList.selectedEntry).toContainText('qkept2');

    await test.step('a FieldWorks project of the same name has its own', async () => {
      await openLikeTheApp({type: 'fwdata'});
      await expect(listSearch()).toHaveValue('');
    });
  });

  test('a filter on a publication, until that publication is deleted', async () => {
    await createWords('qpub', 2);
    // The demo ignores this filter, which the backends apply.
    await page.evaluate(() => {
      const api = window.__PLAYWRIGHT_UTILS__.demoApi as unknown as {
        getFilteredEntries: (query?: string, options?: IFilterQueryOptions) => IEntry[]};
      const filtered = api.getFilteredEntries.bind(api);
      api.getFilteredEntries = (query, options) => {
        const entries = filtered(query, options);
        const filterOn = options?.filter?.gridifyFilter?.includes('PublishIn.Id=2');
        return filterOn ? entries.filter(entry => entry.lexemeForm.seh === 'qpub1') : entries;
      };
    });
    const filterIcon = page.getByRole('button', {name: 'Toggle filters'}).locator('.i-mdi-filter');

    await openLikeTheApp();
    await listSearch().fill('qpub');
    await page.getByRole('button', {name: 'Toggle filters'}).click();
    await page.getByRole('combobox').filter({hasText: 'Any publication'}).click();
    await page.getByRole('option', {name: 'School Dictionary'}).click();
    await page.keyboard.press('Escape');
    await expect(headwords()).toHaveText(['qpub1']);

    await page.evaluate(() => {
      const {demoApi} = window.__PLAYWRIGHT_UTILS__;
      const getPublications = demoApi.getPublications.bind(demoApi);
      demoApi.getPublications = () => new Promise(resolve => setTimeout(() => resolve(getPublications()), 1000));
      const seen = window as unknown as {sawHidden: boolean};
      new MutationObserver(() => seen.sawHidden ||= document.body.textContent.includes('qpub2')).observe(document.body, {childList: true, subtree: true, characterData: true});
    });
    await openLikeTheApp();
    await expect(headwords()).toHaveText(['qpub1']);
    await expect(filterIcon).toBeVisible();
    await expect(page.getByRole('button', {name: 'Remove filter: School Dictionary'})).toBeVisible();
    // Not even for a moment, while the publications load
    expect(await page.evaluate(() => (window as unknown as {sawHidden?: boolean}).sawHidden)).toBe(false);

    await page.evaluate(() => {
      const {demoApi} = window.__PLAYWRIGHT_UTILS__;
      const getPublications = demoApi.getPublications.bind(demoApi);
      demoApi.getPublications = async () => (await getPublications()).filter(publication => publication.id !== '2');
    });
    await openLikeTheApp();
    await expect(headwords()).toHaveText(['qpub1', 'qpub2']);
    await expect(filterIcon).toHaveCount(0);
  });

  test('on a phone it comes back as the list, not the open word', async () => {
    await openOnPhone();
    await setUp();
    await page.goBack();
    await expect(listSearch()).toBeVisible();
    await page.getByRole('button', {name: 'Toggle sidebar'}).first().click();
    await page.getByRole('button', {name: 'Dashboard'}).click();
    await expect(projectPage.entriesList.table).toHaveCount(0);
    await page.getByRole('button', {name: 'Toggle sidebar'}).first().click();
    await page.getByRole('button', {name: 'Browse'}).click();
    await expect(listSearch()).toBeVisible();
    await expect(projectPage.entriesList.selectedEntry).toContainText('qkept2');
  });

  test('a word deleted meanwhile is not selected again', async () => {
    await setUp();
    await page.getByRole('button', {name: 'Dashboard'}).click();
    await expect(projectPage.entriesList.table).toHaveCount(0);
    await page.evaluate(async () => {
      const api = window.__PLAYWRIGHT_UTILS__.demoApi;
      const [entry] = await api.searchEntries('qkept2', {offset: 0, count: 1} as never);
      await api.deleteEntry(entry.id);
    });
    await page.getByRole('button', {name: 'Browse'}).click();
    await expect(headwords()).toHaveText(['qkept3', 'qkept1']);
    await expect(page.getByText('Select a word to view details')).toBeVisible();
  });
});

test.describe('Next and previous word', () => {
  for (const viewport of [{width: 1280, height: 720}, PHONE]) {
    test(`say which word of how many it is, at ${viewport.width} pixels`, async () => {
      await createWords('qplace', 3);
      await page.setViewportSize(viewport);
      if (viewport === PHONE) await page.waitForTimeout(300);
      await listSearch().fill('qplace');
      await expect(headwords()).toHaveText(['qplace1', 'qplace2', 'qplace3']);
      await headwords().nth(1).click();
      const place = page.getByTestId('place-in-list');
      await expect(place).toHaveText('2 of 3');
      await nextWord().click();
      await expect(place).toHaveText('3 of 3');
      await expect(place).toBeInViewport({ratio: 1});
      await expect(nextWord()).toBeInViewport({ratio: 1});
    });
  }

  test('follow the list, also with quick presses, and stop at its ends', async () => {
    await createWords('qstep', 4);
    await listSearch().fill('qstep');
    await expect(headwords()).toHaveCount(4);
    await headwords().first().click();
    await expect(openHeadword('qstep1')).toBeVisible();
    await expect(previousWord()).toHaveAttribute('aria-disabled', 'true');

    await nextWord().evaluate((button: HTMLElement) => { for (let i = 0; i < 3; i++) button.click(); });
    await expect(openHeadword('qstep4')).toBeVisible();
    await expect(projectPage.entriesList.selectedEntry).toContainText('qstep4');
    await expect(nextWord()).toHaveAttribute('aria-disabled', 'true');
    await nextWord().click({force: true}); // Playwright waits for a button that is off to turn on
    await expect(openHeadword('qstep4')).toBeVisible();

    await page.keyboard.press('Alt+PageUp');
    await expect(openHeadword('qstep3')).toBeVisible();
  });

  test('save the text that is still being typed', async () => {
    // Texts that keep the order: once a longer one is saved it moves down, and Previous leads elsewhere
    const [first, second] = await createWords('qtyped', 2);
    await listSearch().fill('qtyped');
    await expect(headwords()).toHaveCount(2);
    await headwords().first().click();
    await expect(openHeadword('qtyped1')).toBeVisible();

    await (await projectPage.entryView.getLexemeInput()).fill('qtyped0');
    await page.keyboard.press('Alt+PageDown');
    await expect(openHeadword('qtyped2')).toBeVisible();
    await (await projectPage.entryView.getLexemeInput()).fill('qtyped3');
    await previousWord().click();
    await expect(openHeadword('qtyped0')).toBeVisible();

    await expect.poll(() => projectPage.api.getEntryLexeme(first)).toBe('qtyped0');
    await expect.poll(() => projectPage.api.getEntryLexeme(second)).toBe('qtyped3');
  });

  test('go on from its place when an edit takes the word out of the filtered list', async () => {
    await createWords('qleave', 4);
    await listSearch().fill('qleav');
    await filterMissing('Meanings');
    await expect(headwords()).toHaveCount(4);
    await headwords().nth(1).click();
    await expect(openHeadword('qleave2')).toBeVisible();
    await projectPage.entryView.addSense('filled in');
    await expect(headwords()).toHaveText(['qleave1', 'qleave3', 'qleave4']);
    await expect(openHeadword('qleave2')).toBeVisible();

    await nextWord().click();
    await expect(openHeadword('qleave3')).toBeVisible();
    await previousWord().click();
    await expect(openHeadword('qleave1')).toBeVisible();
  });

  test('go through the results from definitions too', async () => {
    await createWords('qextra', 1);
    for (const id of await createWords('zz', 3)) {
      await page.evaluate(entryId => window.__PLAYWRIGHT_UTILS__.demoApi.createSense(entryId, {
        id: crypto.randomUUID(), entryId, gloss: {}, definition: {en: {spans: [{text: 'qextra', ws: 'en'}]}},
        semanticDomains: [], exampleSentences: [], pictures: [],
      }), id);
    }
    await listSearch().fill('qextra');
    await page.getByRole('button', {name: '3 more results'}).click();
    await expect(headwords()).toHaveText(['qextra1', 'zz1', 'zz2', 'zz3']);
    await headwords().nth(2).click();
    await expect(openHeadword('zz2')).toBeVisible();
    await expect(page.getByTestId('place-in-list')).toHaveText('3 of 4');
    await nextWord().click();
    await expect(openHeadword('zz3')).toBeVisible();
    await expect(nextWord()).toHaveAttribute('aria-disabled', 'true');
    for (const headword of ['zz2', 'zz1', 'qextra1']) {
      await previousWord().click();
      await expect(openHeadword(headword)).toBeVisible();
    }
  });

  test('save the text being typed in the word they leave', async () => {
    const [first, second] = await createWords('qtyped', 2);
    await listSearch().fill('qtyped');
    await expect(headwords()).toHaveCount(2);
    await headwords().first().click();
    await expect(openHeadword('qtyped1')).toBeVisible();
    await (await projectPage.entryView.getLexemeInput()).fill('qtyped1b');
    await page.keyboard.press('Alt+PageDown');
    await expect(openHeadword('qtyped2')).toBeVisible();
    await expect.poll(() => projectPage.api.getEntryLexeme(first)).toBe('qtyped1b');
    expect(await projectPage.api.getEntryLexeme(second)).toBe('qtyped2');
  });

  for (const device of ['desktop', 'phone']) {
    test(`keep a comment being typed with its word, on a ${device}`, async () => {
      if (device === 'phone') await page.setViewportSize(PHONE);
      await enableComments();
      await createWords('qdraft', 2);
      await openLikeTheApp();
      await listSearch().fill('qdraft');
      await expect(headwords()).toHaveCount(2);
      await headwords().first().click();
      await expect(openHeadword('qdraft1')).toBeVisible();
      const comments = page.locator('header').getByRole('button', {name: 'Comments', exact: true});
      const draft = page.getByPlaceholder('Start a conversation');
      await comments.click();
      await page.getByRole('button', {name: 'Start a conversation'}).first().click();
      await draft.fill('about the first');

      await nextWord().click();
      await expect(openHeadword('qdraft2')).toBeVisible();
      if (device === 'phone') await comments.click();
      await expect(page.getByText('No open conversations')).toBeVisible();
      await expect(draft).toHaveCount(0);

      await previousWord().click();
      await expect(openHeadword('qdraft1')).toBeVisible();
      if (device === 'phone') await comments.click();
      await expect(draft).toHaveValue('about the first');
    });
  }

  test('do nothing for a word the search does not list', async () => {
    await createWords('qgone', 2);
    await listSearch().fill('qgone');
    await expect(headwords()).toHaveCount(2);
    await headwords().first().click();
    await expect(openHeadword('qgone1')).toBeVisible();
    await listSearch().fill('qgone2');
    await expect(headwords()).toHaveCount(1);
    await expect(nextWord()).toHaveAttribute('aria-disabled', 'true');
    await expect(previousWord()).toHaveAttribute('aria-disabled', 'true');
    await expect(openHeadword('qgone1')).toBeVisible();
  });

  test('reach far down a list that is not loaded yet', async () => {
    const total = await projectPage.api.countEntries();
    await projectPage.entriesList.scrollToEnd();
    await projectPage.entriesList.entryRows.last().click();
    await expect(nextWord()).toHaveAttribute('aria-disabled', 'true');
    expect(total).toBeGreaterThan(50);
    await previousWord().click();
    await expect(nextWord()).toHaveAttribute('aria-disabled', 'false');
  });

  test('keep the focus on the button, so pressing the key again goes on', async () => {
    await createWords('qfocus', 3);
    await listSearch().fill('qfocus');
    await expect(headwords()).toHaveCount(3);
    await headwords().first().click();
    await expect(openHeadword('qfocus1')).toBeVisible();
    await nextWord().focus();
    await page.keyboard.press('Space');
    await expect(openHeadword('qfocus2')).toBeVisible();
    await expect(nextWord()).toBeFocused();
    await page.keyboard.press('Space');
    await expect(openHeadword('qfocus3')).toBeVisible();
  });

  test('a slow step does not replace a word opened meanwhile', async () => {
    // The 51st word starts a batch that isn't loaded, so stepping to it has to wait for the backend.
    const boundary = await projectPage.api.getHeadwordAtIndex(49);
    await listSearch().evaluate(input => (input as HTMLElement).blur());
    await page.evaluate(() => {
      const api = window.__PLAYWRIGHT_UTILS__.demoApi;
      const getEntries = api.getEntries.bind(api);
      api.getEntries = async options => {
        if (options?.offset === 50) await new Promise(resolve => setTimeout(resolve, 2500));
        return getEntries(options);
      };
    });
    const row = projectPage.entriesList.entryRows.filter({has: page.getByRole('heading', {name: boundary, exact: true})}).first();
    await expect(async () => {
      await projectPage.entriesList.wheelScroll(600);
      await expect(row).toBeInViewport({timeout: 200});
    }).toPass();
    await row.click();
    await expect(openHeadword(boundary)).toBeVisible();
    await nextWord().click();
    // By its name: the list may still scroll to the opened word, and then the first row is another one
    const shown = (await headwords().allTextContents()).map(text => text.trim());
    const otherText = shown[shown.indexOf(boundary) - 1];
    await projectPage.entriesList.entryRows.filter({has: page.getByRole('heading', {name: otherText, exact: true})}).first().click();
    await page.waitForTimeout(3000);
    await expect(openHeadword(otherText)).toBeVisible();
  });

  test('on a phone, the X returns to the list at the word stepped to', async () => {
    await openOnPhone();
    await createWords('qclose', 3);
    await listSearch().fill('qclose');
    await expect(headwords()).toHaveCount(3);
    await headwords().first().click();
    await nextWord().click();
    await expect(openHeadword('qclose2')).toBeVisible();
    await page.locator('header').getByRole('button', {name: 'Close'}).click();
    await page.waitForTimeout(500); // the URL from before the step comes back first
    await expect(projectPage.entriesList.selectedEntry).toContainText('qclose2');
  });

  test('on a phone, Back after the X goes to the page before the list', async () => {
    await page.setViewportSize(PHONE);
    await page.goto('/testing/project-view/dashboard');
    await page.getByRole('button', {name: 'Toggle sidebar'}).first().click();
    await page.getByRole('button', {name: 'Browse'}).click();
    await expect(listSearch()).toBeVisible();
    await expect(projectPage.entriesList.skeletons).toHaveCount(0);
    await headwords().first().click();
    const second = await projectPage.api.getHeadwordAtIndex(1);
    await nextWord().click();
    await expect(openHeadword(second)).toBeVisible();
    await page.locator('header').getByRole('button', {name: 'Close'}).click();
    await expect(projectPage.entriesList.selectedEntry).toContainText(second);
    await page.goBack();
    await expect(projectPage.entriesList.table).toHaveCount(0);
  });

  test('on a phone, the unread filter still opens the comments with the first word', async () => {
    await openOnPhone();
    await enableComments();
    await addUnreadComments(await createWords('qunread', 2));
    await listSearch().fill('qunread');
    await expect(headwords()).toHaveCount(2);
    await page.getByRole('button', {name: '3 unread comments'}).click();
    await expect(page).toHaveURL(/commentsOpen=true/);
    await headwords().first().click();
    await expect(openHeadword('qunread1')).toBeVisible();
    await expect(page.getByText('about it').first()).toBeVisible();
    await nextWord().click();
    await expect(openHeadword('qunread2')).toBeVisible();
    await expect(page.getByText('about it')).toHaveCount(0);
  });

  test('on a phone, and Back returns to the list at that word', async () => {
    await openOnPhone();
    await projectPage.entriesList.entryRows.first().click();
    for (let i = 0; i < 15; i++) await nextWord().click();
    const expected = await projectPage.api.getHeadwordAtIndex(15);
    await expect(openHeadword(expected)).toBeVisible();
    await page.goBack();
    await expect(listSearch()).toBeVisible();
    await expect(projectPage.entriesList.selectedEntry).toContainText(expected);
    await expect(projectPage.entriesList.selectedEntry).toBeInViewport();
  });
});

test('arrow keys move between the rows of the list', async () => {
  await createWords('qarrow', 3);
  await listSearch().fill('qarrow');
  await expect(headwords()).toHaveCount(3);
  const rows = projectPage.entriesList.entryRows;
  await rows.first().focus();
  await page.keyboard.press('ArrowDown');
  await expect(rows.nth(1)).toBeFocused();
  await page.keyboard.press('ArrowUp');
  await page.keyboard.press('ArrowUp');
  await expect(rows.first()).toBeFocused();
  await expect(projectPage.entriesList.selectedEntry).toHaveCount(0);
});
