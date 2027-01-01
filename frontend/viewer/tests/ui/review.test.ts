import type {IHistoryServiceJsInvokable} from '$lib/dotnet-types/generated-types/FwLiteShared/Services/IHistoryServiceJsInvokable';
import {expect, test, type Page} from '@playwright/test';

import type {IEntry} from '$lib/dotnet-types';
import {DemoProjectPage} from './demo-project.page';

const PHONE = {width: 360, height: 740};
/** Longer than the moment in which a word that just came up can't be marked */
const LOOKED = 800;

let projectPage: DemoProjectPage;
let page: Page;

test.beforeEach(async ({page: testPage}) => {
  page = testPage;
  projectPage = new DemoProjectPage(page);
  await openProject();
});

async function openProject() {
  await projectPage.goto();
  await page.evaluate(() => window.__PLAYWRIGHT_UTILS__.setHistoryService(window.__PLAYWRIGHT_UTILS__.demoApi.reviews.history));
}

function bar() { return page.getByTestId('review-bar'); }
function state() { return page.getByTestId('review-state'); }
function markButton() { return bar().getByRole('button', {name: 'Mark reviewed'}); }
function undoButton() { return bar().getByRole('button', {name: 'Undo'}); }
function pill() { return page.getByRole('button', {name: /to review$/}); }
function signs() { return page.getByTestId('review-sign'); }
function rowsOf(text: string | RegExp) { return projectPage.entriesList.entryRows.filter({hasText: text}); }
function openHeadword(text: string) { return page.locator('header h2').filter({hasText: text}); }

async function createWords(prefix: string, count: number): Promise<string[]> {
  const ids: string[] = [];
  for (let i = 1; i <= count; i++) ids.push((await projectPage.api.createEntryWithForms({seh: `${prefix}${i}`})).id);
  return ids;
}

/** Marks by somebody else that a sync brings. They switch reviewing on. */
async function receiveMarks(ids: string[]): Promise<void> {
  await page.evaluate(marked => window.__PLAYWRIGHT_UTILS__.demoApi.receiveMarks(marked, 'Ana', new Date('2026-05-04T12:00:00')), ids);
}

async function receiveChange(id: string, note: string): Promise<void> {
  await page.evaluate(([entryId, text]) =>
    window.__PLAYWRIGHT_UTILS__.demoApi.receiveChange(entryId, (entry: IEntry) => entry.note = {en: {spans: [{text, ws: 'en'}]}}, 'Ben'), [id, note]);
}

function storedState(id: string): Promise<string> {
  return page.evaluate(entryId => window.__PLAYWRIGHT_UTILS__.demoApi.reviews.get(entryId).state, id);
}

/** The words qrev1 to qrev[count] in the list, with a mark somewhere else in the project */
async function openReviewedProject(count = 3): Promise<string[]> {
  const [other] = await createWords('zother', 1);
  await receiveMarks([other]);
  const ids = await createWords('qrev', count);
  await projectPage.entriesList.searchInput.fill('qrev');
  await expect(rowsOf(/qrev/).filter({hasNotText: 'Add to dictionary'})).toHaveCount(count);
  return ids;
}

async function openWord(text: string): Promise<void> {
  await rowsOf(text).first().click();
  await expect(openHeadword(text)).toBeVisible();
  await page.waitForTimeout(LOOKED);
}

test('a word can be marked in a view that makes its fields read-only', async () => {
  const [id] = await openReviewedProject(1);
  await page.evaluate(() => window.__PLAYWRIGHT_UTILS__.addCustomView({
    id: crypto.randomUUID(), name: 'Reviewers', base: 'FwLite' as never,
    entryFields: [{fieldId: 'lexemeForm', isReadOnly: true}], senseFields: [{fieldId: 'gloss', isReadOnly: true}], exampleFields: [],
  }));
  await page.locator('button:has(.i-mdi-layers)').first().click();
  await page.getByRole('radio', {name: 'Reviewers'}).click();
  await page.keyboard.press('Escape');
  await openWord('qrev1');
  await expect(page.locator('[data-field-id="lexemeForm"] button:has(.i-mdi-lock-outline)')).toBeVisible();
  await markButton().click();
  await expect.poll(() => storedState(id)).toBe('Reviewed');
});

test.describe('A project that doesn\'t review', () => {
  test('shows nothing of it but a menu item, and the first mark brings the rest', async () => {
    const [id] = await createWords('qrev', 1);
    await projectPage.entriesList.searchInput.fill('qrev');
    await openWord('qrev1');
    await expect(bar()).toHaveCount(0);
    await expect(pill()).toHaveCount(0);
    await expect(signs()).toHaveCount(0);

    await page.locator('header').getByRole('button', {name: 'More options'}).or(page.locator('header').getByRole('button').last()).last().click();
    await page.getByRole('menuitem', {name: 'Mark reviewed'}).click();
    await expect(state()).toContainText(/Reviewed by .?Demo User/);
    expect(await storedState(id)).toBe('Reviewed');
    await expect(pill()).toHaveText('0 to review');
    await expect(signs()).toHaveCount(1);

    // Undone, the controls stay for as long as the project is open
    await undoButton().click();
    await expect(state()).toHaveText('Not reviewed yet');
    await expect(signs()).toHaveCount(0);
    await expect(pill()).toHaveText('1 to review');
  });

  test('says why the first mark wasn\'t set when the word had just changed', async () => {
    const [id] = await createWords('qrev', 1);
    await projectPage.entriesList.searchInput.fill('qrev');
    await openWord('qrev1');
    await page.locator('header').getByRole('button').last().click();
    const item = page.getByRole('menuitem', {name: 'Mark reviewed'});
    await expect(item).toBeVisible();
    // in the page, to be faster than the moment that is given for looking
    await page.evaluate(async entryId => {
      const {demoApi} = window.__PLAYWRIGHT_UTILS__;
      demoApi.receiveChange(entryId, entry => entry.note = {en: {spans: [{text: 'just now', ws: 'en'}]}}, 'Ben');
      while (!document.body.textContent.includes('just now')) await new Promise(requestAnimationFrame);
      document.querySelectorAll<HTMLElement>('[role=menuitem]').forEach(element => {
        if (element.textContent.includes('Mark reviewed')) element.click();
      });
    }, id);
    await expect(page.getByTestId('changed-while-open')).toBeVisible();
    await expect(state()).toHaveText('Not reviewed yet');
    expect(await storedState(id)).toBe('NotReviewed');
  });

  test('gets the controls when somebody else\'s first mark arrives', async () => {
    const [id] = await createWords('qrev', 1);
    await projectPage.entriesList.searchInput.fill('qrev');
    await openWord('qrev1');
    await expect(bar()).toHaveCount(0);
    await receiveMarks([id]);
    await expect(state()).toContainText(/Reviewed by .?Ana.?, May 4, 2026/);
    await expect(signs().first()).toHaveText('Reviewed');
  });

  test('a FieldWorks project neither shows nor asks for anything', async () => {
    const [id] = await createWords('qrev', 1);
    await receiveMarks([id]);
    await page.evaluate(async () => {
      const utils = window.__PLAYWRIGHT_UTILS__;
      const fail = () => { throw new Error('not supported'); };
      const supported = utils.demoApi.supportedFeatures.bind(utils.demoApi);
      Object.assign(utils.demoApi, {
        supportedFeatures: async () => ({...await supported(), reviews: false}),
        getEntryWithReview: fail, getEntryReviews: fail, hasReviewMarks: fail,
      });
      await utils.setWrite(true);
    });
    await projectPage.entriesList.searchInput.fill('qrev');
    await openWord('qrev1');
    await expect(bar()).toHaveCount(0);
    await expect(pill()).toHaveCount(0);
    await expect(signs()).toHaveCount(0);
    await receiveChange(id, 'still loads');
    await expect(page.getByText('still loads').filter({visible: true}).first()).toBeVisible();
  });
});

test.describe('The open word', () => {
  test('says since when it changed, what changed and who did it', async () => {
    const [id] = await openReviewedProject(1);
    await receiveMarks([id]);
    await receiveChange(id, 'first');
    await openWord('qrev1');
    await expect(state()).toContainText(/Changed since .?Ana.? reviewed it on May 4, 2026/);
    await expect(signs()).toHaveText('Changed since it was reviewed');
    const what = bar().getByRole('button', {name: 'What changed'});
    await expect(what).toHaveAttribute('aria-expanded', 'false');
    await what.click();
    await expect(page.getByTestId('changes-since')).toContainText('Ben');
    await expect(page.getByTestId('changes-since')).toContainText('Note');

    await markButton().click();
    await expect(state()).toContainText(/Reviewed by .?Demo User/);
    await expect(page.getByTestId('changes-since')).toHaveCount(0);
    await expect(signs()).toHaveText('Reviewed');
  });

  test('says which change the app made by itself, after a merge', async () => {
    const [id] = await openReviewedProject(1);
    await receiveMarks([id]);
    await receiveChange(id, 'kept');
    await page.evaluate(() => {
      const {history} = window.__PLAYWRIGHT_UTILS__.demoApi.reviews;
      const changesSinceReview = history.changesSinceReview.bind(history);
      history.changesSinceReview = async (entryId) => (await changesSinceReview(entryId)).map(commit => ({
        ...commit,
        // eslint-disable-next-line @typescript-eslint/naming-convention -- as it is stored
        metadata: {...commit.metadata, extraMetadata: {TakenAlong: 'true'}},
        changes: commit.changes.map(change => ({...change, info: {...change.info, keptFrom: {id: 'goes', headword: 'numba', homographNumber: 2}}})),
      }));
    });
    await openWord('qrev1');
    await bar().getByRole('button', {name: 'What changed'}).click();
    await expect(page.getByTestId('changes-since').getByTestId('kept-after-merge')).toHaveText('Text kept automatically after merging “numba₂”');
  });

  test('a change that arrives while it is open isn\'t seen by a click that was already on its way', async () => {
    const [id] = await openReviewedProject(1);
    await openWord('qrev1');
    await receiveChange(id, 'came with a sync');
    await expect(page.getByTestId('changed-while-open')).toBeVisible();
    await expect(page.getByText('came with a sync').filter({visible: true}).first()).toBeVisible();
    await expect(markButton()).toHaveAttribute('aria-disabled', 'true');
    await markButton().dispatchEvent('click');
    expect(await storedState(id)).toBe('NotReviewed');

    await page.waitForTimeout(LOOKED);
    await markButton().click();
    await expect(state()).toContainText('Reviewed by');
    await expect(page.getByTestId('changed-while-open')).toHaveCount(0);
    expect(await storedState(id)).toBe('Reviewed');
  });

  test('an own picture is no change by somebody else', async () => {
    const [id] = await openReviewedProject(1);
    await page.evaluate(async entryId => {
      const sense = {id: crypto.randomUUID(), entryId, order: 1, gloss: {en: 'one'}, definition: {}, semanticDomains: [], exampleSentences: [], pictures: []};
      await window.__PLAYWRIGHT_UTILS__.demoApi.createSense(entryId, sense);
    }, id);
    await openWord('qrev1');
    const buffer = Buffer.from('iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==', 'base64');
    await page.locator('[data-field-id="pictures"] input[type="file"]').setInputFiles({name: 'photo.png', mimeType: 'image/png', buffer});
    await page.getByRole('dialog').getByRole('button', {name: /Submit|Add picture/}).click();
    await expect(page.getByRole('dialog')).toHaveCount(0);
    await expect(page.getByRole('button', {name: 'Picture actions'})).toBeVisible();
    await page.waitForTimeout(LOOKED);
    await expect(page.getByTestId('changed-while-open')).toHaveCount(0);

    await markButton().click();
    await expect(state()).toContainText('Reviewed by');
    expect(await storedState(id)).toBe('Reviewed');
  });

  test('a change that is stored but not yet on the screen isn\'t seen', async () => {
    const [id] = await openReviewedProject(1);
    await openWord('qrev1');
    // stored without the event that makes the app load it
    await page.evaluate(entryId => window.__PLAYWRIGHT_UTILS__.demoApi.reviews.addChange(entryId, 'Ben'), id);
    await markButton().click();
    await expect(state()).toContainText('Changed since');
    expect(await storedState(id)).toBe('ChangedSince');
  });

  test('what the reviewer is typing is saved and counts as seen', async () => {
    const [id] = await openReviewedProject(1);
    await openWord('qrev1');
    const field = page.locator('[data-field-id="citationForm"], [style*="citationForm"]').first().getByRole('textbox').first();
    await field.click();
    await field.fill('typo fixed');
    await markButton().click();
    await expect(state()).toContainText('Reviewed by');
    expect(await storedState(id)).toBe('Reviewed');
    expect(JSON.stringify(await projectPage.api.getEntry(id))).toContain('typo fixed');
    await expect(page.getByTestId('changed-while-open')).toHaveCount(0);

    // and an edit after that makes it stale
    await field.click();
    await field.fill('another');
    await field.blur();
    await expect(state()).toContainText('Changed since');
    await expect(page.getByTestId('changed-while-open')).toHaveCount(0);
  });

  test('typing is saved also when the button is pressed without leaving the field', async () => {
    const [id] = await openReviewedProject(1);
    await openWord('qrev1');
    const field = page.locator('[data-field-id="citationForm"], [style*="citationForm"]').first().getByRole('textbox').first();
    await field.click();
    await field.fill('still typing');
    await markButton().dispatchEvent('click');
    await expect(state()).toContainText('Reviewed by');
    expect(await storedState(id)).toBe('Reviewed');
    expect(JSON.stringify(await projectPage.api.getEntry(id))).toContain('still typing');
  });

  test('a mark that can\'t be stored leaves the word as it was', async () => {
    const [id] = await openReviewedProject(1);
    await openWord('qrev1');
    await page.evaluate(() => {
      const api = window.__PLAYWRIGHT_UTILS__.demoApi;
      const mark = api.markReviewed.bind(api);
      let failed = false;
      api.markReviewed = entries => {
        if (failed) return mark(entries);
        failed = true;
        return Promise.reject(new Error('The disk is full'));
      };
    });
    await markButton().click();
    await expect(page.getByText('The disk is full')).toBeVisible();
    await expect(state()).toHaveText('Not reviewed yet');
    await markButton().click();
    await expect(state()).toContainText('Reviewed by');
    expect(await storedState(id)).toBe('Reviewed');
  });

  test('a name written from right to left keeps its place before the date', async () => {
    const [id] = await openReviewedProject(1);
    await page.evaluate(entryId => window.__PLAYWRIGHT_UTILS__.demoApi.receiveMarks([entryId], 'אבג', new Date('2026-05-04T12:00:00')), id);
    await openWord('qrev1');
    const left = (text: string) => state().evaluate((element, part) => {
      const node = document.createTreeWalker(element, NodeFilter.SHOW_TEXT, {acceptNode: ({data}: Text) => data.includes(part) ? 1 : 2}).nextNode()!;
      const range = document.createRange();
      const start = node.textContent!.indexOf(part);
      range.setStart(node, start);
      range.setEnd(node, start + part.length);
      return range.getBoundingClientRect().left;
    }, text);
    const places = [await left('Reviewed by'), await left('אבג'), await left('May'), await left('2026')];
    expect(places).toEqual(places.toSorted((a, b) => a - b));
  });

  test('those who can\'t edit see the marks but set none', async () => {
    const [first, second] = await openReviewedProject(2);
    await receiveMarks([first]);
    await receiveChange(second, 'x');
    await page.evaluate(() => window.__PLAYWRIGHT_UTILS__.setWrite(false));
    await openWord('qrev1');
    await expect(state()).toContainText('Reviewed by');
    await expect(bar().getByRole('button')).toHaveCount(0);
    await openWord('qrev2');
    await expect(state()).toHaveText('Not reviewed yet');
    await expect(bar().getByRole('button')).toHaveCount(0);
    await expect(pill()).toBeVisible();
    await page.locator('header').getByRole('button').last().click();
    await expect(page.getByRole('menuitem').first()).toBeVisible();
    await expect(page.getByRole('menuitem', {name: /review/i})).toHaveCount(0);
  });

  test('a deleted word can\'t be marked', async () => {
    const [id] = await openReviewedProject(1);
    await openWord('qrev1');
    await expect(markButton()).toBeVisible();
    await projectPage.api.deleteEntry(id);
    await expect(page.getByText('This word was deleted')).toBeVisible();
    await expect(markButton()).toHaveCount(0);
  });
});

test.describe('Going through the words to review', () => {
  test('goes on to the next word, and Undo brings the last one back', async () => {
    const ids = await openReviewedProject(3);
    await expect(pill()).toHaveText('3 to review');
    await pill().click();
    await expect(page.getByTestId('active-filters')).toContainText('To review');
    await openWord('qrev1');
    await markButton().click();
    await expect(openHeadword('qrev2')).toBeVisible();
    await expect(page.getByTestId('review-done')).toContainText('qrev1');
    await expect(pill()).toHaveText('2 to review');
    await expect(rowsOf('qrev1')).toHaveCount(0);

    await page.getByTestId('review-done').getByRole('button', {name: 'Undo'}).click();
    await expect(openHeadword('qrev1')).toBeVisible();
    await expect(state()).toHaveText('Not reviewed yet');
    await expect(pill()).toHaveText('3 to review');
    expect(await storedState(ids[0])).toBe('NotReviewed');
  });

  test('Undo leaves a newer mark by somebody else alone', async () => {
    const [first] = await openReviewedProject(3);
    await pill().click();
    await openWord('qrev1');
    await markButton().click();
    await expect(openHeadword('qrev2')).toBeVisible();
    await receiveChange(first, 'x');
    await receiveMarks([first]);
    await page.getByTestId('review-done').getByRole('button', {name: 'Undo'}).click();
    await expect(openHeadword('qrev1')).toBeVisible();
    await expect(state()).toContainText(/Reviewed by .?Ana/);
    await expect(undoButton()).toHaveCount(0);
    expect(await storedState(first)).toBe('Reviewed');
  });

  test('says nothing is left only when no match in a definition is left either', async () => {
    const [word] = await openReviewedProject(1);
    for (const id of await createWords('zdefinition', 2)) {
      await page.evaluate(entryId => window.__PLAYWRIGHT_UTILS__.demoApi.createSense(entryId, {id: crypto.randomUUID(), entryId,
        definition: {en: {spans: [{text: 'like qrev', ws: 'en'}]}}, gloss: {}, semanticDomains: [], exampleSentences: [], pictures: []}), id);
    }
    await receiveMarks([word]);
    await pill().click();
    await page.getByRole('button', {name: /2 more results/}).click();
    await openWord('zdefinition2');
    await markButton().click();
    await expect(openHeadword('zdefinition1')).toBeVisible();
    await expect(markButton()).toHaveAttribute('aria-disabled', 'false');
    await markButton().click();
    await expect(bar()).toContainText('Nothing left to review in this list.');
  });

  test('a double click marks one word, not the next one too', async () => {
    const ids = await openReviewedProject(3);
    await pill().click();
    await openWord('qrev1');
    await markButton().dblclick();
    await expect(openHeadword('qrev2')).toBeVisible();
    await page.waitForTimeout(LOOKED);
    expect(await Promise.all(ids.map(storedState))).toEqual(['Reviewed', 'NotReviewed', 'NotReviewed']);
  });

  for (const [device, size] of [['phone', PHONE], ['computer', {width: 1280, height: 800}]] as const) {
    test(`the button stays under the finger from word to word on a ${device}`, async () => {
      await page.setViewportSize(size);
      await projectPage.goto();
      const ids = await openReviewedProject(3);
      await pill().click();
      await openWord('qrev1');
      const {x, y, width, height} = (await markButton().boundingBox())!;
      for (const word of ['qrev2', 'qrev3']) {
        await page.mouse.click(x + width / 2, y + height / 2);
        await expect(openHeadword(word)).toBeVisible();
        await expect(markButton()).toHaveAttribute('aria-disabled', 'false');
        expect(await markButton().boundingBox()).toEqual({x, y, width, height});
      }
      expect(await Promise.all(ids.map(storedState))).toEqual(['Reviewed', 'Reviewed', 'NotReviewed']);
    });
  }

  test('works with the keyboard alone, and the focus stays on the button', async () => {
    const ids = await openReviewedProject(3);
    await pill().focus();
    await page.keyboard.press('Space');
    await openWord('qrev1');
    await markButton().focus();
    for (const word of ['qrev2', 'qrev3']) {
      await page.keyboard.press('Enter');
      await expect(openHeadword(word)).toBeVisible();
      await expect(markButton()).toBeFocused();
      await expect(markButton()).toHaveAttribute('aria-disabled', 'false');
    }
    expect(await Promise.all(ids.map(storedState))).toEqual(['Reviewed', 'Reviewed', 'NotReviewed']);
  });

  test('after the end of the list come the words that were skipped, and the last one stays open', async () => {
    const ids = await openReviewedProject(3);
    await pill().click();
    await openWord('qrev2');
    await markButton().click();
    await expect(openHeadword('qrev3')).toBeVisible();
    await markButton().click();
    await expect(openHeadword('qrev1')).toBeVisible();
    await markButton().click();
    await expect(bar()).toContainText('Nothing left to review in this list.');
    await expect(openHeadword('qrev1')).toBeVisible();
    await expect(undoButton().last()).toBeVisible();
    expect(await Promise.all(ids.map(storedState))).toEqual(['Reviewed', 'Reviewed', 'Reviewed']);
  });

  test('the list says how many words the filter hides, and clearing it brings them back', async () => {
    const [first] = await openReviewedProject(3);
    await receiveMarks([first]);
    await pill().click();
    await expect(page.getByTestId('results-line')).toContainText(/2 words\s*·\s*1 hidden by filters\./);
    await page.getByRole('button', {name: 'Remove filter: To review'}).click();
    await expect(page.getByTestId('results-line')).toHaveText('3 words');
    await expect(pill()).toHaveAttribute('aria-pressed', 'false');
  });

  test('also when the view itself hides nothing', async () => {
    const [first] = await openReviewedProject(3);
    await receiveMarks([first]);
    await page.getByRole('button').filter({has: page.locator('.i-mdi-layers')}).first().click();
    await page.getByRole('radio', {name: 'FieldWorks Classic'}).click();
    await page.keyboard.press('Escape');
    await pill().click();
    await expect(page.getByTestId('results-line')).toContainText(/2 \w+\s*·\s*1 hidden by filters\./);
  });

  test('without the filter, marking stays on the word', async () => {
    const [id] = await openReviewedProject(3);
    await openWord('qrev1');
    await markButton().click();
    await expect(state()).toContainText('Reviewed by');
    await expect(undoButton()).toHaveAttribute('aria-disabled', 'false');
    await expect(openHeadword('qrev1')).toBeVisible();
    await expect(page.getByTestId('review-done')).toHaveCount(0);
    await undoButton().click();
    await expect(state()).toHaveText('Not reviewed yet');
    expect(await storedState(id)).toBe('NotReviewed');
  });

  test('the filter is still on after a reload, also before anybody\'s mark is known', async () => {
    await openReviewedProject(1);
    await pill().click();
    await expect(page.getByTestId('active-filters')).toContainText('To review');
    // the demo's words and marks are gone after a reload
    await page.reload();
    await expect(page.getByTestId('active-filters')).toContainText('To review');
    await expect(pill()).toHaveAttribute('aria-pressed', 'true');
    await pill().click();
    await expect(pill()).toHaveCount(0);
  });

  test('a reviewed word that the filter hides isn\'t offered as a new one', async () => {
    const [first] = await openReviewedProject(3);
    await receiveMarks([first]);
    await pill().click();
    await projectPage.entriesList.searchInput.fill('qrev1');
    await expect(page.getByRole('status').filter({hasText: 'No words found'}).first()).toBeVisible();
    await page.waitForTimeout(1000);
    await expect(page.getByText('Add to dictionary')).toHaveCount(0);
  });

  test('a word that changes on another device comes back', async () => {
    const [first] = await openReviewedProject(2);
    await receiveMarks([first]);
    await pill().click();
    await expect(rowsOf('qrev1')).toHaveCount(0);
    await receiveChange(first, 'x');
    await expect(rowsOf('qrev1')).toHaveCount(1);
    await expect(pill()).toHaveText('2 to review');
  });
});

test('the number to review is readable in a narrow list', async () => {
  await page.setViewportSize({width: 800, height: 600});
  await openReviewedProject(2);
  const text = pill().getByText('2 to review');
  // as wide as its text, so nothing is cut off
  expect(await text.evaluate(element => {
    const range = document.createRange();
    range.selectNodeContents(element);
    return element.parentElement!.getBoundingClientRect().width - range.getBoundingClientRect().width;
  })).toBeGreaterThan(20);
  const [button, list] = [(await pill().boundingBox())!, (await projectPage.entriesList.table.boundingBox())!];
  expect(button.x + button.width).toBeLessThanOrEqual(list.x + list.width);
});

test('fits on a phone and goes on there too', async () => {
  await page.setViewportSize(PHONE);
  await openProject();
  const ids = await openReviewedProject(2);
  await receiveMarks([ids[0]]);
  await receiveChange(ids[0], 'x');
  await pill().click();
  await openWord('qrev1');
  await bar().getByRole('button', {name: 'What changed'}).click();
  await expect(page.getByTestId('changes-since')).toContainText('Ben');
  expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBeLessThanOrEqual(PHONE.width);
  await markButton().click();
  await expect(openHeadword('qrev2')).toBeVisible();
  await page.goBack();
  await expect(signs()).toHaveCount(0);
  await expect(pill()).toHaveText('1 to review');
});

test('what changed says that a meaning was restored, not that it came from another word', async () => {
  await openProject();
  const [id] = await openReviewedProject(1);
  await receiveMarks([id]);
  await receiveChange(id, 'x');
  await page.evaluate(() => {
    const undelete = {patchDocument: [{op: 'replace', path: '/DeletedAt', value: null}]};
    const info = {entry: {headword: 'word', homographNumber: 0}, sense: {label: 'gloss', number: '2'}};
    window.__PLAYWRIGHT_UTILS__.setHistoryService({
      changesSinceReview: () => Promise.resolve([{
        commitId: 'r', timestamp: '2026-10-02T10:00:00Z', metadata: {authorName: 'Ben', extraMetadata: {['RestoredEntry']: 'sense'}},
        changes: [
          {entity: {commitId: 'r', entityId: 'sense', index: 0, change: {$type: 'jsonPatch:Sense', ...undelete}}, info},
          {entity: {commitId: 'r', entityId: 'example', index: 1, change: {$type: 'jsonPatch:ExampleSentence', ...undelete}}, info},
          {entity: {commitId: 'r', entityId: 'sense', index: 2, change: {$type: 'MoveSenseToEntryChange'}}, info},
        ],
      }]),
      listActivityAuthors: () => Promise.resolve([]),
    } as unknown as IHistoryServiceJsInvokable);
  });
  await openWord('qrev1');
  await bar().getByRole('button', {name: 'What changed'}).click();

  const changes = page.getByTestId('changes-since');
  await expect(changes).toContainText('Restored meaning');
  await expect(changes).not.toContainText('Moved');
  await expect(changes).not.toContainText('example');
});

test('the view options stay beside the order of the list when words are to be reviewed', async () => {
  await openReviewedProject();
  await expect(pill()).toBeVisible();
  const options = (await page.getByRole('button', {name: 'View options'}).first().boundingBox())!;
  const row = (await page.getByRole('button', {name: /Best match|Headword|Word/}).first().boundingBox())!;
  const list = (await projectPage.entriesList.searchInput.boundingBox())!;
  expect(options.y).toBeLessThan(row.y + row.height);
  expect(options.x + options.width).toBeGreaterThan(list.x + list.width - 10);
});
