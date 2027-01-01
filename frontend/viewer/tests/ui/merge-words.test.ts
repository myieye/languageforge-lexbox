import {expect, test, type Page} from '@playwright/test';
import type {IEntry, ISense} from '$lib/dotnet-types';
import type {IHistoryServiceJsInvokable} from '$lib/dotnet-types/generated-types/FwLiteShared/Services/IHistoryServiceJsInvokable';
import {DemoProjectPage} from './demo-project.page';

const rich = (ws: string, text: string) => ({[ws]: {spans: [{ws, text}]}});
const STAYS = '0b6e4c5a-0000-4000-8000-000000000001';
const GOES = '0b6e4c5a-0000-4000-8000-000000000002';
const AFFIX = '0b6e4c5a-0000-4000-8000-000000000003';

function sense(id: string, entryId: string, gloss: ISense['gloss'], more: Partial<ISense> = {}): ISense {
  return {id, entryId, gloss, definition: {}, semanticDomains: [], exampleSentences: [], pictures: [], ...more};
}
function word(id: string, form: string, senses: ISense[], more: object = {}): IEntry {
  return {
    id, lexemeForm: {seh: form}, citationForm: {}, literalMeaning: {}, note: {}, morphType: 'Stem', homographNumber: 0, senses,
    components: [], complexForms: [], complexFormTypes: [], variantOf: [], variants: [], publishIn: [], ...more,
  } as IEntry;
}

/** kalumba₁ (child, beginner) and its duplicate kalumba₂ (Child; young one), and a suffix of the same form */
function words(): IEntry[] {
  return [
    word(STAYS, 'kalumba', [sense('s1', STAYS, {en: 'child', pt: 'criança'}), sense('s2', STAYS, {en: 'beginner'})], {homographNumber: 1, note: rich('en', 'Check the tone.')}),
    word(GOES, 'kalumba', [sense('s3', GOES, {en: 'Child; young one'}, {definition: rich('en', 'not yet grown up')})], {homographNumber: 2, note: rich('en', 'Ask again.')}),
    word(AFFIX, 'kalumba', [sense('s4', AFFIX, {en: 'small'})], {morphType: 'Suffix'}),
  ];
}

async function start(page: Page, entries = words()): Promise<void> {
  await new DemoProjectPage(page).goto();
  await page.evaluate(async (entries) => {
    // The demo project's date field would add that not everything is shown
    window.__PLAYWRIGHT_UTILS__.setCustomFields([]);
    for (const entry of entries) await window.__PLAYWRIGHT_UTILS__.demoApi.createEntry(entry, {includeComplexFormsAndComponents: true, autoAddMainPublication: false});
  }, entries);
}

async function openEntry(page: Page, id: string) {
  // Within the app: a reload would start a new demo project
  await page.evaluate((id) => {
    history.pushState({}, '', `/testing/project-view/browse?entryId=${id}&entryOpen=true`);
    window.dispatchEvent(new PopStateEvent('popstate'));
  }, id);
  await expect(openWord(page)).toContainText('kalumba');
}

/** The open word's own heading: the list has headings too */
const openWord = (page: Page) => page.locator('header h2');

function getEntry(page: Page, id: string): Promise<IEntry | undefined> {
  return page.evaluate(id => window.__PLAYWRIGHT_UTILS__.demoApi.getEntry(id), id);
}
const candidates = (page: Page) => page.getByTestId('merge-candidate');
const summary = (page: Page) => page.getByTestId('merge-summary');
const mergeButton = (page: Page) => page.getByRole('button', {name: 'Merge words'});

const menuButton = (page: Page) => page.locator('header button').filter({has: page.locator('.i-mdi-dots-vertical')});

async function openPicker(page: Page) {
  await menuButton(page).click();
  await page.getByRole('menuitem', {name: 'Merge with another word'}).or(page.getByRole('button', {name: 'Merge with another word'})).click();
}

async function openMerge(page: Page) {
  await openEntry(page, GOES);
  await openPicker(page);
  await candidates(page).filter({hasText: 'beginner'}).click();
  await expect(page.getByRole('heading', {name: 'Merge words'})).toBeFocused();
}

test('down goes from the search box to the words to merge with', async ({page}) => {
  await start(page);
  await openEntry(page, GOES);
  await openPicker(page);
  const search = page.getByPlaceholder('Find word...');
  await search.fill('kalumba');
  await expect(candidates(page).filter({hasText: 'beginner'})).toBeVisible();
  await search.press('ArrowDown');
  await expect(candidates(page).first()).toBeFocused();
  await page.keyboard.press('Enter');
  await expect(page.getByRole('heading', {name: 'Merge words'})).toBeFocused();
});

/** The project's activity, with one change: to that word */
async function openActivityOf(page: Page, entryId: string) {
  await page.evaluate(async (id) => {
    const {demoApi, setHistoryService, setWrite} = window.__PLAYWRIGHT_UTILS__;
    const features = demoApi.supportedFeatures.bind(demoApi);
    demoApi.supportedFeatures = async () => ({...await features(), history: true});
    const metadata = {extraMetadata: {}};
    const change = {index: 0, commitId: 'commit', entityId: id, authoredModelVersion: 1, change: {$type: 'jsonPatch:Entry', entityId: id, patchDocument: []}};
    const entry = await demoApi.getEntry(id);
    setHistoryService({
      listActivityAuthors: () => Promise.resolve([]),
      listActivityChangeTypes: () => Promise.resolve([]),
      projectActivity: (skip: number) => Promise.resolve(skip ? [] : [{commitId: 'commit', timestamp: new Date().toISOString(), metadata, changes: [{entity: change, info: {}}]}]),
      loadChangeContext: () => Promise.resolve({commitId: 'commit', changeIndex: 0, changeName: 'Edit', entityType: 'Entry', affectedEntries: [entry]}),
      getDeletedEntry: () => Promise.resolve(undefined),
    } as never);
    await setWrite(true); // refetches the features
    history.pushState({}, '', '/testing/project-view/activity');
    window.dispatchEvent(new PopStateEvent('popstate'));
  }, entryId);
}

test('numbers the meanings below another one as the word itself does', async ({page}) => {
  const [stays, ...others] = words();
  stays.senses[1].parentSenseId = 's1';
  await start(page, [stays, ...others]);
  await openMerge(page);

  await expect(page.getByTestId('merge-preview')).toContainText('1.1');
  await expect(page.getByRole('heading', {name: /^Meaning /})).toHaveText(['Meaning 1: child', 'Meaning 1.1: beginner', 'Meaning 2: Child; young one']);
  await page.getByRole('button', {name: 'Join with another meaning'}).last().click();
  await expect(page.getByRole('menuitem')).toHaveText(['Meaning 1: child', 'Meaning 1.1: beginner']);
});

test('counts only examples with a sentence', async ({page}) => {
  const example = (id: string, senseId: string, sentence: object) => ({id, senseId, sentence, translations: []});
  const withExamples = (id: string, wordId: string) => sense(id, wordId, {en: id}, {
    exampleSentences: [example(`${id}-empty`, id, {}), example(`${id}-blank`, id, rich('seh', ' ')), example(`${id}-written`, id, rich('seh', 'Kalumba uyu.'))] as ISense['exampleSentences'],
  });
  await start(page, [word(STAYS, 'kalumba', [withExamples('beginner', STAYS)]), word(GOES, 'kalumba', [withExamples('child', GOES)])]);
  await openEntry(page, GOES);
  await openPicker(page);
  const other = candidates(page).filter({hasText: 'beginner'});
  await expect(other).toContainText('1 example');
  await other.click();
  await expect(page.getByRole('heading', {name: 'Merge words'})).toBeFocused();
  await expect(page.getByText('1 example', {exact: true}).first()).toBeVisible();
  await expect(page.getByText(/[23456] examples/)).toHaveCount(0);
});

test('merges a duplicate, combines the same meaning, and undoes it', async ({page}) => {
  await start(page);
  const before = [await getEntry(page, STAYS), await getEntry(page, GOES)];
  await openEntry(page, GOES);
  await openPicker(page);
  // Homographs come first, and the refused one says why
  await expect(candidates(page).first()).toContainText('kalumba');
  await expect(candidates(page).filter({hasText: 'small'})).toBeDisabled();
  await expect(candidates(page).filter({hasText: 'small'})).toContainText('One is a stem, the other an affix');
  await candidates(page).filter({hasText: 'beginner'}).click();

  await expect(page.getByText('kalumba₁ stays. kalumba₂ becomes part of it.')).toBeVisible();
  await expect(page.getByTestId('merge-preview')).toContainText('Check the tone.; Ask again.');
  await expect(summary(page)).toHaveText('Everything is kept');
  await page.getByRole('button', {name: 'Join them'}).click();
  await expect(page.getByRole('heading', {name: 'Meaning 1: child; young one'})).toBeFocused();
  await expect(page.getByTestId('merge-preview')).toContainText('child; young one');
  await mergeButton(page).click();

  await expect(page.getByText('Merged kalumba₂ into kalumba₁')).toBeVisible();
  expect(await getEntry(page, GOES)).toBeFalsy();
  const merged = (await getEntry(page, STAYS))!;
  expect(merged.senses.map(s => s.gloss.en)).toEqual(['child; young one', 'beginner']);
  expect(merged.senses[0].gloss.pt).toBe('criança');

  await page.getByRole('button', {name: 'Undo'}).click();
  await expect.poll(async () => [await getEntry(page, STAYS), await getEntry(page, GOES)]).toEqual(before);
  await expect(openWord(page)).toHaveAttribute('title', 'kalumba₂');
});

test('joined meanings of a FieldWorks project can lose what FieldWorks Lite does not show', async ({page}) => {
  await start(page);
  await page.evaluate(() => window.__PLAYWRIGHT_UTILS__.setHistoryService({} as never, {name: 'p', code: 'p', id: 'p', clientId: 'p', role: 'Editor', fwProjectId: 'fw'} as never));
  await openEntry(page, GOES);
  await openPicker(page);
  await candidates(page).filter({hasText: 'beginner'}).click();
  await expect(summary(page)).toContainText('Everything is kept');
  await expect(page.getByTestId('merge-not-shown')).toBeHidden();
  await page.getByRole('button', {name: 'Join them'}).click();
  await expect(summary(page)).toContainText('Everything shown here is kept');
  await expect(page.getByTestId('merge-not-shown')).toContainText('only that of the first is kept');
});

test('words that cannot be merged come last, however many there are', async ({page}) => {
  const affixes = Array.from({length: 12}, (_, i) => word(`0b6e4c5a-0000-4000-8000-0000000001${i + 10}`, 'kalumba', [], {morphType: 'Suffix'}));
  await start(page, [...affixes, ...words(), word('0b6e4c5a-0000-4000-8000-000000000200', 'kalumbana', [])]);
  await openEntry(page, GOES);
  await openPicker(page);

  await expect(candidates(page).first()).toContainText('beginner');
  await expect(candidates(page).nth(1)).toContainText('kalumbana');
  await expect(page.getByRole('region', {name: 'Can\'t be merged'}).getByTestId('merge-candidate').first()).toBeDisabled();
  const disabled = await candidates(page).evaluateAll(all => all.map(one => (one as HTMLButtonElement).disabled || one.getAttribute('aria-disabled') === 'true'));
  expect(disabled.lastIndexOf(false)).toBeLessThan(disabled.indexOf(true));
});

test('the message about a merge is replaced when the merge did not last', async ({page}) => {
  await start(page);
  await openMerge(page);
  await mergeButton(page).click();
  await expect(page.getByText('Merged kalumba₂ into kalumba₁')).toBeVisible();

  // As when somebody else's change arrives that turns the merge into nothing
  await page.evaluate(id => window.__PLAYWRIGHT_UTILS__.demoApi.undoMergeEntries(id), GOES);
  await expect(page.getByText('kalumba₂ is there again')).toBeVisible();
  await expect(page.getByText('Merged kalumba₂ into kalumba₁')).toBeHidden();
  await expect(page.getByRole('button', {name: 'Undo', exact: true})).toBeHidden();
});

test('the message about a merge goes away, but not while somebody is in it', async ({page}) => {
  await page.clock.install();
  await start(page);
  await openMerge(page);
  await mergeButton(page).click();
  const message = page.getByText('Merged kalumba₂ into kalumba₁');
  await expect(message).toBeVisible();
  await page.mouse.move(1, 1); // the button that was clicked is where the message appears
  await page.clock.runFor(20_000);
  const undo = page.getByRole('button', {name: 'Undo', exact: true});
  await page.keyboard.press('Tab'); // so that the browser shows where the focus is
  await undo.focus();
  await page.clock.runFor(60_000);
  await expect(message).toBeVisible();

  await undo.blur();
  await page.clock.runFor(31_000);
  await expect(message).toBeHidden();
});

test('lists what is lost, and swaps the two', async ({page}) => {
  const [stays, goes] = words();
  await start(page, [{...stays, literalMeaning: {}, components: [link(STAYS, GOES)]}, {...goes, lexemeForm: {seh: 'karumba'}, complexForms: [link(STAYS, GOES)]}]);
  await openEntry(page, STAYS);
  await openPicker(page);
  await page.getByRole('dialog').getByRole('textbox').fill('karumba');
  await candidates(page).filter({hasText: 'karumba'}).click();

  await expect(summary(page)).toHaveText('2 things will be lost');
  await page.getByRole('button', {name: '2 things will be lost'}).click();
  const lost = page.getByTestId('merge-lost');
  await expect(page.getByRole('heading', {name: 'Will be lost'})).toBeFocused();
  // Not the value that stays
  await expect(lost.locator('.line-through')).toHaveText(['karumba']);
  await expect(lost).toContainText('The link between');
  await lost.getByRole('button', {name: 'Change Word'}).click();
  await expect(page.getByRole('radio', {checked: true}).first()).toBeFocused();

  // The same spelling stays chosen
  await page.locator('[data-merge-choice^="entry|lexemeForm"]').getByRole('radio', {name: 'karumba'}).click();
  await page.getByRole('button', {name: 'Keep the other word'}).click();
  await expect(page.locator('[data-merge-choice^="entry|lexemeForm"]').getByRole('radio', {name: 'karumba'})).toBeChecked();
  await mergeButton(page).click();
  await expect.poll(async () => (await getEntry(page, GOES))?.lexemeForm.seh).toBe('karumba');
  expect(await getEntry(page, STAYS)).toBeFalsy();
  expect((await getEntry(page, GOES))!.senses).toHaveLength(3);
});

test('in a FieldWorks project, the other lexeme form is kept as an allomorph', async ({page}) => {
  const [stays, goes] = words();
  await start(page, [stays, {...goes, lexemeForm: {seh: 'karumba'}}]);
  await page.evaluate(() => window.__PLAYWRIGHT_UTILS__.setAllomorphs([]));
  await openEntry(page, STAYS);
  await openPicker(page);
  await page.getByRole('dialog').getByRole('textbox').fill('karumba');
  await candidates(page).filter({hasText: 'karumba'}).click();

  await expect(page.getByTestId('merge-allomorph')).toHaveText('Kept as an allomorph: karumba');
  await expect(summary(page)).toContainText('Everything is kept');
  await expect(page.getByTestId('merge-lost')).toBeHidden();
  const choice = page.locator('[data-merge-choice^="entry|lexemeForm"]');
  await expect(choice).toContainText('Kept as an allomorph');
  await expect(choice).not.toContainText('Will be lost');
  await expect(choice.locator('.line-through')).toHaveCount(0);
  await choice.getByRole('radio', {name: 'karumba'}).click();
  await expect(page.getByTestId('merge-allomorph')).toHaveText('Kept as an allomorph: kalumba');
});

test('in a project that FieldWorks Lite merges itself, the other lexeme form is lost', async ({page}) => {
  const [stays, goes] = words();
  await start(page, [stays, {...goes, lexemeForm: {seh: 'karumba'}}]);
  await openEntry(page, STAYS);
  await openPicker(page);
  await page.getByRole('dialog').getByRole('textbox').fill('karumba');
  await candidates(page).filter({hasText: 'karumba'}).click();

  const choice = page.locator('[data-merge-choice^="entry|lexemeForm"]');
  await expect(choice).toContainText('Will be lost');
  await expect(choice.locator('.line-through')).toHaveText('karumba');
  await expect(page.getByTestId('merge-lost')).toContainText('karumba');
  await expect(page.getByTestId('merge-allomorph')).toBeHidden();
});

test('lists formatting that is lost although the text is kept', async ({page}) => {
  const [stays, goes] = words();
  const note = (format: object) => ({note: {en: {spans: [{ws: 'en', text: 'Check the tone.', ...format}]}}});
  await start(page, [{...stays, ...note({bold: 'On'})}, {...goes, ...note({italic: 'On'})}] as IEntry[]);
  await openMerge(page);

  await expect(summary(page)).toHaveText('1 thing will be lost');
  await expect(page.getByTestId('merge-lost')).toContainText('The formatting of "Check the tone."');
});

function link(complexFormEntryId: string, componentEntryId: string) {
  return {id: 'link', complexFormEntryId, componentEntryId};
}

test('works with the keyboard only', async ({page}) => {
  await start(page);
  await openEntry(page, GOES);
  await menuButton(page).focus();
  await page.keyboard.press('Enter');
  const item = page.getByRole('menuitem', {name: 'Merge with another word'});
  await expect(item).toBeVisible();
  // The menu moves the focus a moment after the key
  await expect(async () => {
    await page.keyboard.press('ArrowDown');
    await expect(item).toBeFocused({timeout: 300});
  }).toPass({timeout: 10_000});
  await page.keyboard.press('Enter');
  await expect(page.getByRole('dialog').getByRole('textbox')).toBeFocused();
  await expect(candidates(page).filter({hasText: 'beginner'})).toBeVisible();
  await tabTo(page, candidates(page).filter({hasText: 'beginner'}));
  await page.keyboard.press('Enter');
  await expect(page.getByRole('heading', {name: 'Merge words'})).toBeFocused();
  await tabTo(page, page.getByRole('button', {name: 'Join them'}));
  await page.keyboard.press('Enter');
  await expect(page.getByRole('heading', {name: 'Meaning 1: child; young one'})).toBeFocused();
  // Arrows choose: keep both, then only the first
  await tabTo(page, page.getByRole('radio', {checked: true}).last());
  await page.keyboard.press('ArrowDown');
  await tabTo(page, mergeButton(page));
  await page.keyboard.press('Enter');
  await expect.poll(async () => (await getEntry(page, STAYS))?.senses[0].gloss.en).toBe('child');
});

async function tabTo(page: Page, target: ReturnType<Page['getByRole']>) {
  for (let i = 0; i < 40; i++) {
    if (await target.evaluate(el => el === document.activeElement)) return;
    await page.keyboard.press('Tab');
  }
  await expect(target).toBeFocused();
}

/** Without the picker, which wouldn't offer some of them */
async function goToMerge(page: Page, id: string, otherId: string) {
  await page.evaluate(([id, otherId]) => {
    history.pushState({}, '', `/testing/project-view/merge?entryId=${id}&otherId=${otherId}`);
    window.dispatchEvent(new PopStateEvent('popstate'));
  }, [id, otherId]);
}

test('refuses a stem and an affix, and words that are linked through others', async ({page}) => {
  const [stays, goes, affix] = words();
  // GOES is a part of 'between1', that one of 'between2', and that one of STAYS
  const ids = [GOES, '0b6e4c5a-0000-4000-8000-000000000004', '0b6e4c5a-0000-4000-8000-000000000005', STAYS];
  const links = ids.slice(1).map((id, i) => ({id: `link${i}`, complexFormEntryId: id, componentEntryId: ids[i]}));
  const linked = (entry: IEntry): IEntry => ({...entry, components: links.filter(l => l.complexFormEntryId === entry.id), complexForms: links.filter(l => l.componentEntryId === entry.id)});
  await start(page, [stays, goes, word(ids[1], 'between1', []), word(ids[2], 'between2', [])].map(linked).concat(affix));

  await goToMerge(page, STAYS, AFFIX);
  await expect(page.getByTestId('merge-problem')).toContainText('One is a stem and the other an affix');
  // Until the links are checked, the button is disabled anyway
  await page.waitForTimeout(2000);
  await expect(mergeButton(page)).toBeDisabled();
  await goToMerge(page, STAYS, GOES);
  await expect(page.getByTestId('merge-problem')).toContainText('linked to the other through another word');
  await expect(mergeButton(page)).toBeDisabled();
});

test.describe('when something changes meanwhile', () => {
  test('text typed right before is part of the merge, also when saving it is slow', async ({page}) => {
    await start(page);
    await openEntry(page, GOES);
    await page.evaluate(() => {
      const api = window.__PLAYWRIGHT_UTILS__.demoApi;
      const update = api.updateEntry.bind(api);
      api.updateEntry = async (...args) => {
        await new Promise(resolve => setTimeout(resolve, 3000));
        return update(...args);
      };
    });
    await page.locator('[data-field-id="note"] [contenteditable="true"]').first().click();
    await page.keyboard.press('End');
    await page.keyboard.type(' Soon.');
    await openPicker(page);
    await candidates(page).filter({hasText: 'beginner'}).click();
    await expect(page.getByTestId('merge-preview')).toContainText('Check the tone.; Ask again. Soon.');
    await expect(page.getByTestId('merge-changed')).toBeHidden();
  });

  test('says so when the word is still there, because somebody changed something', async ({page}) => {
    await start(page);
    await openMerge(page);
    await page.evaluate(() => {
      const api = window.__PLAYWRIGHT_UTILS__.demoApi;
      api.mergeEntries = (_source, target) => Promise.resolve(target);
    });
    await mergeButton(page).click();
    await expect(page.getByText('kalumba₂ is still there, because somebody else just changed one of the two words.')).toBeVisible();
    await expect(page.getByText('Merged kalumba₂ into kalumba₁')).toBeHidden();
  });

  test('a word that was edited after the page opened is shown again before anything is saved', async ({page}) => {
    await start(page);
    await openMerge(page);
    // Without an event, as when it arrives late
    await page.evaluate((id) => {
      const api = window.__PLAYWRIGHT_UTILS__.demoApi as unknown as {_entries: IEntry[]};
      const entry = api._entries.find(e => e.id === id)!;
      entry.note = {en: {spans: [{ws: 'en', text: 'Tone is checked.'}]}};
    }, STAYS);
    await mergeButton(page).click();
    await expect(page.getByTestId('merge-changed')).toBeVisible();
    await expect(page.getByTestId('merge-preview')).toContainText('Tone is checked.; Ask again.');
    expect(await getEntry(page, GOES)).toBeTruthy();

    await mergeButton(page).click();
    await expect.poll(async () => (await getEntry(page, STAYS))?.note.en.spans.map(s => s.text).join('')).toBe('Tone is checked.; Ask again.');
  });

  test('a change from somewhere else is said next to the button, however far down the page is', async ({page}) => {
    await page.setViewportSize({width: 360, height: 640});
    await start(page);
    await openMerge(page);
    await page.getByRole('heading', {name: 'Meaning 3'}).scrollIntoViewIfNeeded();
    await page.evaluate(async (id) => {
      const api = window.__PLAYWRIGHT_UTILS__.demoApi;
      const entry = (await api.getEntry(id))!;
      await api.updateEntry(entry, {...entry, note: {en: {spans: [{ws: 'en', text: 'Tone is checked.'}]}}});
    }, STAYS);
    await expect(page.getByTestId('merge-changed')).toBeInViewport({ratio: 1});
    await expect(mergeButton(page)).toBeInViewport({ratio: 1});
  });

  test('a slow merge does not take the user away from where they went meanwhile', async ({page}) => {
    await start(page);
    await openMerge(page);
    await page.evaluate(() => {
      const api = window.__PLAYWRIGHT_UTILS__.demoApi;
      const merge = api.mergeEntries.bind(api);
      api.mergeEntries = async (...args) => {
        await new Promise<void>((resolve) => window.addEventListener('test-answer', () => resolve()));
        return merge(...args);
      };
    });
    await mergeButton(page).click();
    await page.goBack();
    await openEntry(page, AFFIX);
    const url = page.url();
    await page.evaluate(() => window.dispatchEvent(new Event('test-answer')));

    await expect(page.getByText('Merged kalumba₂ into kalumba₁')).toBeVisible();
    expect(page.url()).toBe(url);
    await page.getByRole('button', {name: 'Undo', exact: true}).click();
    await expect.poll(async () => !!await getEntry(page, GOES)).toBe(true);
  });

  test('a word that is gone stops the merge', async ({page}) => {
    await start(page);
    await openMerge(page);
    await page.evaluate((id) => window.__PLAYWRIGHT_UTILS__.demoApi.deleteEntry(id), GOES);
    await expect(page.getByTestId('merge-missing')).toContainText('no longer exists');
    await expect(mergeButton(page)).toBeDisabled();
  });

  test('a double click merges once', async ({page}) => {
    await start(page);
    await openMerge(page);
    await page.evaluate(() => {
      const api = window.__PLAYWRIGHT_UTILS__.demoApi;
      const merge = api.mergeEntries.bind(api);
      const counter = window as unknown as {merges: number};
      counter.merges = 0;
      api.mergeEntries = (...args) => { counter.merges++; return merge(...args); };
    });
    await mergeButton(page).dblclick();
    await expect(page.getByText('Merged kalumba₂ into kalumba₁')).toBeVisible();
    expect(await page.evaluate(() => (window as unknown as {merges: number}).merges)).toBe(1);
  });

  test('a word that is merged away while it is open keeps the typed text and never saves to it', async ({page}) => {
    await start(page);
    await openEntry(page, GOES);
    const note = page.locator('[data-field-id="note"] [contenteditable="true"]').first();
    await note.click();
    await page.keyboard.press('End');
    await page.keyboard.type(' Soon.');
    await page.evaluate(async ([stays, goes]) => {
      const api = window.__PLAYWRIGHT_UTILS__.demoApi;
      const [target, source] = [(await api.getEntry(stays))!, (await api.getEntry(goes))!];
      api.updateEntry = () => { throw new Error('saved to a word that is gone'); };
      await api.mergeEntries(source, target, target, {});
    }, [STAYS, GOES]);

    const alert = page.getByTestId('merged-entry-alert');
    await expect(alert).toContainText('This word was merged into kalumba₁.');
    await expect(alert).toContainText("Your last edit wasn't saved.");
    await expect(alert.getByText('Ask again. Soon.')).toBeVisible();
    await page.evaluate(() => {
      navigator.clipboard.writeText = (text) => Promise.resolve(void Object.assign(window, {copied: text}));
    });
    await alert.getByRole('button', {name: 'Copy'}).click();
    await expect.poll(() => page.evaluate(() => (window as unknown as {copied?: string}).copied)).toBe('Ask again. Soon.');
    await expect(page.locator('[data-field-id="note"]').getByText('Ask again. Soon.')).toBeVisible();
    await expect(page.getByRole('button', {name: 'Restore'})).toBeHidden();

    await page.evaluate(() => { delete (window.__PLAYWRIGHT_UTILS__.demoApi as Partial<typeof window.__PLAYWRIGHT_UTILS__.demoApi>).updateEntry; });
    await alert.getByRole('button', {name: 'Undo merge'}).click();
    await expect(alert).toBeHidden();
    await expect.poll(async () => (await getEntry(page, GOES))?.note.en.spans.map(s => s.text).join('')).toBe('Ask again. Soon.');
  });

  test('an edit that left no text is not called something to copy', async ({page}) => {
    await start(page);
    await openEntry(page, GOES);
    const note = page.locator('[data-field-id="note"] [contenteditable="true"]').first();
    await note.click();
    await page.keyboard.press('ControlOrMeta+a');
    await page.keyboard.press('Delete');
    await expect(note).toHaveText('');
    await page.evaluate(async ([stays, goes]) => {
      const api = window.__PLAYWRIGHT_UTILS__.demoApi;
      const [target, source] = [(await api.getEntry(stays))!, (await api.getEntry(goes))!];
      await api.mergeEntries(source, target, target, {});
    }, [STAYS, GOES]);

    const alert = page.getByTestId('merged-entry-alert');
    await expect(alert).toContainText("Your last edit wasn't saved.");
    await expect(alert).toContainText('Undo the merge to save it.');
    await expect(alert).not.toContainText('copy');
    await alert.getByRole('button', {name: 'Undo merge'}).click();
    await expect(alert).toBeHidden();
    await expect.poll(async () => (await getEntry(page, GOES))?.note.en?.spans.length ?? 0).toBe(0);
  });

  test('after "Undo merge" nothing can be typed until the text that was typed before is back too', async ({page}) => {
    await start(page);
    await openEntry(page, GOES);
    const note = page.locator('[data-field-id="note"]').first();
    await note.locator('[contenteditable="true"]').first().click();
    await page.keyboard.press('End');
    await page.keyboard.type(' Soon.');
    await page.evaluate(async ([stays, goes]) => {
      const api = window.__PLAYWRIGHT_UTILS__.demoApi;
      const [target, source] = [(await api.getEntry(stays))!, (await api.getEntry(goes))!];
      await api.mergeEntries(source, target, target, {});
      // The word is back, and says so, long before the answer comes
      const undoMergeEntries = api.undoMergeEntries.bind(api);
      api.undoMergeEntries = async (id) => {
        const undone = await undoMergeEntries(id);
        await new Promise<void>((resolve) => window.addEventListener('test-answer', () => resolve()));
        return undone;
      };
      const update = api.updateEntry.bind(api);
      Object.assign(window, {saves: 0});
      api.updateEntry = (before, after) => {
        (window as unknown as {saves: number}).saves++;
        return update(before, after);
      };
    }, [STAYS, GOES]);
    const alert = page.getByTestId('merged-entry-alert');
    await expect(alert).toContainText("Your last edit wasn't saved.");

    await alert.getByRole('button', {name: 'Undo merge'}).click();
    await expect.poll(async () => !!await getEntry(page, GOES)).toBe(true);
    await page.waitForTimeout(600); // the demo takes 300 ms to load
    await expect(note.locator('[contenteditable="true"]')).toHaveCount(0);
    await expect(note).toContainText('Ask again. Soon.');

    await page.evaluate(() => window.dispatchEvent(new Event('test-answer')));
    await expect(alert).toBeHidden();
    await expect(note.locator('[contenteditable="true"]').first()).toHaveText('Ask again. Soon.');
    expect((await getEntry(page, GOES))?.note.en.spans.map(s => s.text).join('')).toBe('Ask again. Soon.');
    expect(await page.evaluate(() => (window as unknown as {saves: number}).saves)).toBe(1);
  });

  test('typed text that "Undo merge" could not save is tried again, and the word is not called deleted', async ({page}) => {
    await start(page);
    await openEntry(page, GOES);
    const note = page.locator('[data-field-id="note"]').first();
    await note.locator('[contenteditable="true"]').first().click();
    await page.keyboard.press('End');
    await page.keyboard.type(' Soon.');
    await page.evaluate(async ([stays, goes]) => {
      const api = window.__PLAYWRIGHT_UTILS__.demoApi;
      const [target, source] = [(await api.getEntry(stays))!, (await api.getEntry(goes))!];
      await api.mergeEntries(source, target, target, {});
      const update = api.updateEntry.bind(api);
      api.updateEntry = async () => {
        api.updateEntry = update;
        // Long after the page heard that the word is back
        await new Promise(resolve => setTimeout(resolve, 1500));
        throw new Error('Test: saving failed');
      };
    }, [STAYS, GOES]);
    const alert = page.getByTestId('merged-entry-alert');
    await expect(alert).toContainText("Your last edit wasn't saved.");

    await alert.getByRole('button', {name: 'Undo merge'}).click();
    await expect(alert).toBeHidden({timeout: 10_000});
    await expect.poll(async () => (await getEntry(page, GOES))?.note.en.spans.map(s => s.text).join('')).toBe('Ask again. Soon.');
    await expect(page.getByRole('button', {name: 'Restore'})).toBeHidden();
    await expect(note.locator('[contenteditable="true"]').first()).toHaveText('Ask again. Soon.');
  });

  test('after "Undo merge" nothing can be typed until then either after leaving the word and coming back', async ({page}) => {
    await start(page);
    await openEntry(page, GOES);
    const note = page.locator('[data-field-id="note"]').first();
    await note.locator('[contenteditable="true"]').first().click();
    await page.keyboard.press('End');
    await page.keyboard.type(' Soon.');
    await page.evaluate(async ([stays, goes]) => {
      const api = window.__PLAYWRIGHT_UTILS__.demoApi;
      const [target, source] = [(await api.getEntry(stays))!, (await api.getEntry(goes))!];
      await api.mergeEntries(source, target, target, {});
      // The word is back, and says so, long before the answer comes
      const undoMergeEntries = api.undoMergeEntries.bind(api);
      api.undoMergeEntries = async (id) => {
        const undone = await undoMergeEntries(id);
        await new Promise<void>((resolve) => window.addEventListener('test-answer', () => resolve()));
        return undone;
      };
    }, [STAYS, GOES]);
    const alert = page.getByTestId('merged-entry-alert');
    await expect(alert).toContainText("Your last edit wasn't saved.");

    await alert.getByRole('button', {name: 'Undo merge'}).click();
    await expect.poll(async () => !!await getEntry(page, GOES)).toBe(true);
    await openEntry(page, STAYS);
    await expect(note).toContainText('Check the tone.');
    await openEntry(page, GOES);
    await expect(note).toContainText('Ask again.');
    await expect(note.locator('[contenteditable="true"]')).toHaveCount(0);

    // Also while the text is on its way to the screen
    await page.evaluate((id) => {
      const api = window.__PLAYWRIGHT_UTILS__.demoApi;
      const getEntry = api.getEntry.bind(api);
      let isHeld = false;
      window.addEventListener('test-answer', () => isHeld = true, {once: true});
      api.getEntry = async (entryId) => {
        const isNext = isHeld && entryId === id;
        if (isNext) isHeld = false;
        const entry = await getEntry(entryId);
        if (isNext) await new Promise<void>((resolve) => window.addEventListener('test-loaded', () => resolve()));
        return entry;
      };
    }, GOES);
    await page.evaluate(() => window.dispatchEvent(new Event('test-answer')));
    await page.waitForTimeout(1000);
    await expect(note.locator('[contenteditable="true"]')).toHaveCount(0);
    await page.evaluate(() => window.dispatchEvent(new Event('test-loaded')));
    await expect(note.locator('[contenteditable="true"]').first()).toHaveText('Ask again. Soon.');
  });

  test('text typed in a word that was merged away is saved when somebody else undoes the merge', async ({page}) => {
    await start(page);
    await openEntry(page, GOES);
    const note = page.locator('[data-field-id="note"] [contenteditable="true"]').first();
    await note.click();
    await page.keyboard.press('End');
    await page.keyboard.type(' Soon.');
    await page.evaluate(async ([stays, goes]) => {
      const api = window.__PLAYWRIGHT_UTILS__.demoApi;
      const [target, source] = [(await api.getEntry(stays))!, (await api.getEntry(goes))!];
      await api.mergeEntries(source, target, target, {});
    }, [STAYS, GOES]);
    const alert = page.getByTestId('merged-entry-alert');
    await expect(alert).toContainText("Your last edit wasn't saved.");

    await page.evaluate((goes) => window.__PLAYWRIGHT_UTILS__.demoApi.undoMergeEntries(goes), GOES);
    await expect(alert).toBeHidden();
    await expect(page.getByText('Ask again. Soon.').first()).toBeVisible();
    await expect.poll(async () => (await getEntry(page, GOES))?.note.en.spans.map(s => s.text).join('')).toBe('Ask again. Soon.');
  });

  for (const to of ['page', 'word'] as const) {
    test(`leaving a merged word for another ${to} shows the text that wasn't saved, and doesn't say that the word was deleted`, async ({page}) => {
      await start(page);
      await openEntry(page, GOES);
      await page.locator('[data-field-id="note"] [contenteditable="true"]').first().click();
      await page.keyboard.press('End');
      await page.keyboard.type(' Soon.');
      await page.evaluate(async ([stays, goes]) => {
        const api = window.__PLAYWRIGHT_UTILS__.demoApi;
        const [target, source] = [(await api.getEntry(stays))!, (await api.getEntry(goes))!];
        await api.mergeEntries(source, target, target, {});
      }, [STAYS, GOES]);
      const alert = page.getByTestId('merged-entry-alert');
      await expect(alert).toContainText("Your last edit wasn't saved.");

      if (to === 'page') await page.getByRole('button', {name: 'Dashboard'}).click();
      else await alert.getByRole('button', {name: /^Go to/}).click();
      await expect(alert).toBeHidden();
      const message = page.locator('[data-sonner-toast]');
      await expect(message).toContainText('were not saved');
      await expect(message).toContainText('Ask again. Soon.');
    });
  }

  test('text that was saved before a merge arrived is named once, and apart from what was only typed', async ({page}) => {
    await start(page);
    await openEntry(page, GOES);
    const field = (id: string) => page.locator(`[data-field-id="${id}"] [contenteditable="true"]`).first();
    await field('note').click();
    await page.keyboard.press('End');
    await page.keyboard.type(' Soon.');
    await field('definition').click(); // saves the note
    await expect.poll(async () => JSON.stringify((await getEntry(page, GOES))?.note)).toContain('Soon.');
    await page.keyboard.press('End');
    await page.keyboard.type(' at all');
    // A sync brings the merge, and the app takes the saved text along
    await page.evaluate(async ([stays, goes]) => {
      const {demoApi: api, receiveLateEdits} = window.__PLAYWRIGHT_UTILS__;
      const [target, source] = [(await api.getEntry(stays))!, (await api.getEntry(goes))!];
      await api.mergeEntries(source, target, target, {});
      receiveLateEdits([{mergedEntryId: goes, entryId: stays, headword: 'kalumba', takenAlong: true, leftOut: []}]);
    }, [STAYS, GOES]);

    const alert = page.getByTestId('merged-entry-alert');
    await expect(alert).toContainText("Your last edit wasn't saved.");
    await expect(alert).toContainText('not yet grown up at all');
    await expect(alert).not.toContainText('Soon.');
    const messages = page.locator('[data-sonner-toast]');
    await expect(messages).toHaveCount(1);
    await expect(messages).toContainText('The new texts are in kalumba₁ now.');
  });

  test('what was typed in a merged word is still there after the page is loaded again', async ({page}) => {
    await start(page);
    await openEntry(page, GOES);
    await page.locator('[data-field-id="note"] [contenteditable="true"]').first().click();
    await page.keyboard.press('End');
    await page.keyboard.type(' Soon.');
    await page.evaluate(async ([stays, goes]) => {
      const api = window.__PLAYWRIGHT_UTILS__.demoApi;
      const [target, source] = [(await api.getEntry(stays))!, (await api.getEntry(goes))!];
      await api.mergeEntries(source, target, target, {});
    }, [STAYS, GOES]);
    await expect(page.getByTestId('merged-entry-alert')).toContainText("Your last edit wasn't saved.");
    await page.reload();
    // The demo has forgotten the merge and what start() wrote, so the edit is redone in the word as it was
    const message = page.locator('[data-sonner-toast]').filter({hasText: /were not saved|while you were changing it/});
    await expect.poll(async () => JSON.stringify(await getEntry(page, GOES).catch(() => '')) + (await message.allInnerTexts()).join()).toContain('Soon.');
  });

  test('the "Edit word" dialog never saves to a word that is merged away, and saves after an undo', async ({page}) => {
    await start(page);
    await openActivityOf(page, GOES);
    await page.getByRole('button', {name: /^Edit word/}).click();
    const dialog = page.getByRole('dialog', {name: 'Edit word'});
    await dialog.locator('[data-field-id="note"] [contenteditable="true"]').first().click();
    await page.keyboard.press('End');
    await page.keyboard.type(' Soon.');
    await page.evaluate(async ([stays, goes]) => {
      const api = window.__PLAYWRIGHT_UTILS__.demoApi;
      const [target, source] = [(await api.getEntry(stays))!, (await api.getEntry(goes))!];
      const update = api.updateEntry.bind(api);
      Object.assign(window, {refused: 0});
      api.updateEntry = async (before, after) => {
        if (await api.getEntry(before.id)) return update(before, after);
        (window as unknown as {refused: number}).refused++;
        throw new Error('saved to a word that is gone');
      };
      await api.mergeEntries(source, target, target, {});
    }, [STAYS, GOES]);

    const alert = dialog.getByTestId('merged-entry-alert');
    await expect(alert).toContainText('This word was merged into kalumba₁.');
    await expect(alert).toContainText("Your last edit wasn't saved.");
    await expect(alert.getByText('Ask again. Soon.')).toBeVisible();
    await expect(alert.getByRole('button', {name: 'Copy'})).toBeVisible();
    const update = dialog.getByRole('button', {name: 'Save'});
    await expect(update).toBeDisabled();
    await expect(dialog).toContainText('Ask again. Soon.');
    // The dialog saves then
    await page.evaluate(() => window.dispatchEvent(new Event('pagehide')));
    await page.waitForTimeout(300);
    expect(await page.evaluate(() => (window as unknown as {refused: number}).refused)).toBe(0);

    await alert.getByRole('button', {name: 'Undo merge'}).click();
    await expect(alert).toBeHidden();
    await update.click();
    await expect(dialog).toBeHidden();
    await expect.poll(async () => (await getEntry(page, GOES))?.note.en.spans.map(s => s.text).join('')).toBe('Ask again. Soon.');
    expect((await getEntry(page, STAYS))!.note).toEqual(rich('en', 'Check the tone.'));
  });

  test('the "Edit word" dialog offers what was typed in a merged word to copy when it closes', async ({page}) => {
    await start(page);
    await openActivityOf(page, GOES);
    await page.getByRole('button', {name: /^Edit word/}).click();
    const dialog = page.getByRole('dialog', {name: 'Edit word'});
    await dialog.locator('[data-field-id="note"] [contenteditable="true"]').first().click();
    await page.keyboard.press('End');
    await page.keyboard.type(' Soon.');
    await page.evaluate(async ([stays, goes]) => {
      const api = window.__PLAYWRIGHT_UTILS__.demoApi;
      const [target, source] = [(await api.getEntry(stays))!, (await api.getEntry(goes))!];
      await api.mergeEntries(source, target, target, {});
    }, [STAYS, GOES]);
    await expect(dialog.getByTestId('merged-entry-alert')).toContainText("Your last edit wasn't saved.");
    await page.keyboard.press('Escape');
    await expect(dialog).toBeHidden();
    const message = page.locator('[data-sonner-toast]').filter({hasText: 'kalumba'});
    await expect(message).toContainText('were not saved');
    await expect(message).toContainText('Ask again. Soon.');
  });

  test('the "Edit word" dialog saves what was typed when a narrower window leaves no room for it', async ({page}) => {
    await start(page);
    await openActivityOf(page, GOES);
    await page.getByRole('button', {name: /^Edit word/}).click();
    const dialog = page.getByRole('dialog', {name: 'Edit word'});
    await dialog.locator('[data-field-id="note"] [contenteditable="true"]').first().click();
    await page.keyboard.press('End');
    await page.keyboard.type(' Soon.');
    await page.setViewportSize({width: 400, height: 800});
    await expect(dialog).toHaveCount(0);
    await expect.poll(async () => (await getEntry(page, GOES))?.note.en.spans.map(s => s.text).join('')).toBe('Ask again. Soon.');
  });

  test('says so when the word it was merged into is deleted later', async ({page}) => {
    await start(page);
    await openEntry(page, GOES);
    await page.evaluate(async ([stays, goes]) => {
      const api = window.__PLAYWRIGHT_UTILS__.demoApi;
      const [target, source] = [(await api.getEntry(stays))!, (await api.getEntry(goes))!];
      await api.mergeEntries(source, target, target, {});
    }, [STAYS, GOES]);
    const alert = page.getByTestId('merged-entry-alert');
    await expect(alert).toContainText('This word was merged into kalumba₁.');

    await page.evaluate((stays) => window.__PLAYWRIGHT_UTILS__.demoApi.deleteEntry(stays), STAYS);
    await expect(alert).toContainText('That one was deleted later.');
    await expect(alert.getByRole('button', {name: 'Go to'})).toBeHidden();
  });

  test('an old link to a merged word leads to the other one', async ({page}) => {
    await start(page);
    await page.evaluate(async ([stays, goes]) => {
      const api = window.__PLAYWRIGHT_UTILS__.demoApi;
      const [target, source] = [(await api.getEntry(stays))!, (await api.getEntry(goes))!];
      await api.mergeEntries(source, target, target, {});
      history.pushState({}, '', `/testing/project-view/browse?entryId=${goes}&entryOpen=true`);
      window.dispatchEvent(new PopStateEvent('popstate'));
    }, [STAYS, GOES]);
    await page.getByTestId('merged-entry-alert').getByRole('button', {name: 'Go to kalumba₁'}).click();
    await expect(openWord(page)).toHaveAttribute('title', 'kalumba₁');
    await expect(page.getByTestId('merged-entry-alert')).toBeHidden();
  });
});

test('says that it can not be undone in a FieldWorks project', async ({page}) => {
  await start(page);
  await page.evaluate(() => window.__PLAYWRIGHT_UTILS__.setMerging(true, false));
  await openMerge(page);
  await expect(summary(page)).toContainText("This can't be undone in this project.");
  await mergeButton(page).click();
  await expect(page.getByText('Merged kalumba₂ into kalumba₁')).toBeVisible();
  await expect(page.getByRole('button', {name: 'Undo'})).toBeHidden();
});

test('is not offered when it is switched off or the project is read-only', async ({page}) => {
  await start(page);
  await openEntry(page, GOES);
  for (const off of [() => window.__PLAYWRIGHT_UTILS__.setMerging(false), () => window.__PLAYWRIGHT_UTILS__.setWrite(false)]) {
    await page.evaluate(off);
    await menuButton(page).click();
    await expect(page.getByRole('menuitem').first()).toBeVisible();
    await expect(page.getByRole('menuitem', {name: 'Merge with another word'})).toBeHidden();
    await page.keyboard.press('Escape');
    await goToMerge(page, GOES, STAYS);
    await expect(page.getByText('Unknown route')).toBeVisible();
    await expect(mergeButton(page)).toBeHidden();
    await openEntry(page, GOES);
    await page.evaluate(async () => {
      await window.__PLAYWRIGHT_UTILS__.setWrite(true);
      await window.__PLAYWRIGHT_UTILS__.setMerging(true);
    });
  }
});

test('texts have the direction of their writing system, whatever they start with', async ({page}) => {
  const mixed = (text: string) => rich('en', `كتاب ${text}`);
  const [stays, goes] = words();
  await start(page, [
    {...stays, note: mixed('one.')},
    {...goes, note: mixed('two.'), senses: [{...goes.senses[0], customFields: {texts: {'field-meaning': mixed('three.')}}}]},
  ] as IEntry[]);
  await page.evaluate(() => window.__PLAYWRIGHT_UTILS__.setCustomFields([
    {id: 'field-meaning', type: 'MultiUnicode', label: 'Remark', name: 'Remark', class: 'LexSense', wsSelector: -1, valuesAreSynced: true}]));
  await openMerge(page);
  const choice = page.locator('[data-merge-choice^="entry|note"]');
  await choice.getByRole('radio', {name: 'كتاب one. kalumba₁'}).click();

  const texts = {preview: page.getByTestId('merge-preview'), choice, lost: page.getByTestId('merge-lost'), meanings: page.locator('[data-meaning]')};
  for (const [where, part] of Object.entries(texts)) {
    const mixedTexts = part.locator('[lang="en"]').filter({hasText: 'كتاب'});
    await expect(mixedTexts.first(), where).toBeVisible();
    for (const text of await mixedTexts.all()) await expect(text, where).toHaveCSS('direction', 'ltr');
  }
});

test('custom fields are joined, or listed when they are not kept', async ({page}) => {
  const audio = 'seh-Zxxx-x-audio';
  const custom = (note: object, source: object) => ({customFields: {texts: {'field-note': note, 'field-source': source}}});
  const [stays, goes] = words();
  await start(page, [
    {...stays, ...custom(rich('en', 'heard in the market'), rich('en', 'book'))},
    {...goes, ...custom(rich('en', 'heard at home'), rich(audio, 'sil-media://x/recording'))},
  ] as IEntry[]);
  await page.evaluate(() => {
    const field = (id: string, type: string, label: string) => ({id, type, label, name: label, class: 'LexEntry', wsSelector: -1, valuesAreSynced: true});
    window.__PLAYWRIGHT_UTILS__.setCustomFields([field('field-note', 'MultiUnicode', 'Fieldwork'), field('field-source', 'String', 'Source')]);
  });
  await openMerge(page);

  await expect(page.getByTestId('merge-preview')).toContainText('Fieldwork heard in the market; heard at home');
  await expect(page.getByTestId('merge-preview')).toContainText('Source book');
  const lost = page.getByTestId('merge-lost');
  await expect(lost.getByRole('listitem')).toHaveCount(1);
  await expect(lost).toContainText('Source');
  await expect(lost.locator('.line-through')).toHaveText('Recording');

  await page.locator('[data-merge-choice="entry|custom:field-note|en"]').getByRole('radio', {name: 'heard at home kalumba₂'}).click();
  await expect(lost.locator('.line-through')).toHaveText(['heard in the market', 'Recording']);
  await mergeButton(page).click();
  await expect(page.getByText('Merged kalumba₂ into kalumba₁')).toBeVisible();
  const {texts} = (await getEntry(page, STAYS))!.customFields!;
  expect(texts).toEqual({'field-note': rich('en', 'heard at home'), 'field-source': rich('en', 'book')});
});

test('custom fields that only FieldWorks can show are named', async ({page}) => {
  await start(page);
  await page.evaluate(() => {
    const field = (id: string, type: string) => ({id, type, label: id, name: id, class: 'LexEntry', wsSelector: -1, valuesAreSynced: false});
    window.__PLAYWRIGHT_UTILS__.setCustomFields([field('Elicited on', 'GenDate'), field('Source', 'String')]);
  });
  await openMerge(page);
  await expect(page.getByTestId('merge-not-shown')).toContainText('Kept, but not shown here: Source');
  await expect(page.getByTestId('merge-not-shown')).toContainText('Not shown here: Elicited on. If both have a value, only that of kalumba₁ is kept.');
  await expect(summary(page)).toHaveText('Everything shown here is kept');
});

test.describe('on a phone', () => {
  test.use({viewport: {width: 390, height: 780}});

  test('the message about a merge takes the place of the one about a deleted word, and both go after the same time', async ({page}) => {
    await start(page, [...words(), word('0b6e4c5a-0000-4000-8000-000000000300', 'qdeleted', [])]);
    await page.evaluate(() => window.__PLAYWRIGHT_UTILS__.setHistoryService({getDeletedParts: () => Promise.resolve({senses: [], exampleSentences: []})} as unknown as IHistoryServiceJsInvokable));
    const messages = page.locator('[data-sonner-toast]');
    async function deleteWord() {
      await page.getByRole('row').filter({hasText: 'qdeleted'}).first().click({button: 'right'});
      await page.getByText('Delete word', {exact: true}).click();
      await page.getByRole('alertdialog').getByRole('button', {name: /^Delete/}).click();
      await expect(messages).toContainText('You can also restore it later in Activity.');
    }
    await new DemoProjectPage(page).entriesList.filterByText('qdeleted');
    await deleteWord();

    await openMerge(page);
    await page.clock.install(); // earlier, the menu wouldn't open on a phone
    await mergeButton(page).click();
    await expect(messages.filter({hasText: 'Merged kalumba₂ into kalumba₁'})).toBeInViewport({ratio: 1});
    await page.clock.runFor(1_000);
    await expect(messages).toHaveCount(1);
    await expect(messages.getByRole('button', {name: 'Undo'})).toBeInViewport({ratio: 1});

    await page.mouse.move(1, 1);
    await page.clock.runFor(31_000);
    await expect(messages).toHaveCount(0);
  });

  test('merges with long texts without sideways scrolling', async ({page}) => {
    const [stays, goes] = words();
    const long = 'averyveryverylongunbreakablewordthatgoesonandonandonandonandon';
    await start(page, [stays, {...goes, lexemeForm: {seh: `kalumba${long}`}, note: rich('en', `${long} ${long}`)}]);
    await openEntry(page, STAYS);
    await openPicker(page);
    await candidates(page).or(page.getByRole('dialog').getByRole('textbox')).first().waitFor();
    await page.getByRole('dialog').getByRole('textbox').fill('kalumbaavery');
    await candidates(page).filter({hasText: 'young one'}).click();
    await expect(page.getByRole('heading', {name: 'Merge words'})).toBeVisible();
    await expect(page.getByTestId('merge-choice').first()).toBeVisible();
    const overflow = await page.evaluate(() => [...document.querySelectorAll('*')].filter(el => el.getBoundingClientRect().right > window.innerWidth + 1).map(el => el.outerHTML.slice(0, 200)));
    expect(overflow).toEqual([]);
    await expect(mergeButton(page)).toBeInViewport();
    await mergeButton(page).click();
    await expect.poll(async () => (await getEntry(page, STAYS))?.senses.length).toBe(3);
  });
});
