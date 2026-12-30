import {expect, test, type Page} from '@playwright/test';
import type {IEntry, ISense} from '$lib/dotnet-types';
import {DemoProjectPage} from './demo-project.page';

const id = (n: number) => `0b6e4c5a-0000-4000-9000-${`${n}`.padStart(12, '0')}`;

function word(n: number, form: string, gloss: string, more: object = {}): IEntry {
  const sense: ISense = {id: `s${n}`, entryId: id(n), gloss: {en: gloss}, definition: {}, semanticDomains: [], exampleSentences: [], pictures: []};
  return {
    id: id(n), lexemeForm: {seh: form}, citationForm: {}, literalMeaning: {}, note: {}, morphType: 'Stem', homographNumber: 0, senses: [sense],
    components: [], complexForms: [], complexFormTypes: [], variantOf: [], variants: [], publishIn: [], ...more,
  } as IEntry;
}
const words = () => [
  word(1, 'zakalumba', 'child', {homographNumber: 1}), word(2, 'zakalumba', 'child', {homographNumber: 2}),
  word(3, 'zatali', 'stone', {homographNumber: 1}), word(4, 'zatali', 'to run', {homographNumber: 2}), word(5, 'zatali', 'stone', {homographNumber: 3}),
  word(6, 'zakoba', 'arm'), word(7, 'zakóba', 'leg'),
  word(8, 'zabemilo', 'river'), word(9, 'zabemila', 'river'),
];

async function start(page: Page, entries = words()): Promise<void> {
  await new DemoProjectPage(page).goto();
  await page.evaluate(async (entries) => {
    const {demoApi} = window.__PLAYWRIGHT_UTILS__;
    // Only these: the demo project has possible duplicates of its own
    for (const {id} of await demoApi.getEntries({count: 10_000, offset: 0} as never)) await demoApi.deleteEntry(id);
    for (const entry of entries) await demoApi.createEntry(entry, {includeComplexFormsAndComponents: true, autoAddMainPublication: false});
  }, entries);
}
async function openList(page: Page) {
  if (page.viewportSize()!.width < 768) await page.getByRole('button', {name: 'Toggle sidebar'}).first().click();
  await page.getByRole('button', {name: 'Possible duplicates'}).click();
  await expect(page.getByRole('heading', {name: 'Possible duplicates'})).toBeVisible();
  await expect(sets(page).first().or(page.getByTestId('duplicates-empty'))).toBeVisible();
}
const sets = (page: Page) => page.getByTestId('duplicate-set');
const set = (page: Page, name: string) => sets(page).filter({has: page.getByRole('heading', {name, exact: true})});
const tab = (page: Page, name: string) => page.getByRole('tab', {name});
const exists = (page: Page, n: number) => page.evaluate(async id => !!await window.__PLAYWRIGHT_UTILS__.demoApi.getEntry(id), id(n));

test('lists those with the same meaning first, says why, and never chooses or merges anything itself', async ({page}) => {
  const withPartOfSpeech = (n: number, partOfSpeechId: string) => {
    const {senses, ...rest} = word(n, 'zanoga', 'chief');
    return {...rest, senses: [{...senses[0], partOfSpeechId}]};
  };
  await start(page, [
    ...words(), withPartOfSpeech(10, 'one'), withPartOfSpeech(11, 'other'),
    ...[[12, 'zama', '6'], [13, 'zama', '6'], [14, 'zabu', '7'], [15, 'zabu', '8']].map(([n, form, gloss]) => word(n as number, form as string, gloss as string, {morphType: 'Suffix'})),
  ]);
  await openList(page);
  await expect(sets(page).getByRole('heading')).toHaveText(['zakalumba', 'zatali', 'zabemila / zabemilo', 'zanoga', 'zakoba / zakóba', '-zama', '-zabu']);
  await expect(page.getByRole('heading', {level: 2})).toHaveText(['Spelled the same, with the same meaning', 'Similar word with the same meaning', 'Spelled the same', 'Only capital letters or accents differ', 'Prefixes and suffixes']);
  await expect(page.getByTestId('duplicate-hints')).toHaveText(['Same meaning', 'Only some have the same meaning', 'Same meaning', 'Same meaning, but another part of speech', 'Accents differ · No meaning in common', 'Same meaning', 'No meaning in common']);
  await expect(page.getByText('Words that are spelled the same are often different words.')).toHaveCount(1);
  await expect(set(page, 'zakalumba').getByTestId('duplicate-word')).toHaveCount(2);
  await expect(set(page, 'zakalumba').getByTestId('duplicate-word').first()).toContainText('child');
  await expect(set(page, 'zakalumba').getByTestId('duplicate-word').first()).toContainText('1 meaning');
  await expect(page.getByRole('checkbox')).toHaveCount(3);
  await expect(page.getByRole('checkbox', {checked: true})).toHaveCount(0);
  await expect(page.getByText('are saved only on this device')).toBeVisible();
  for (let n = 1; n <= 9; n++) expect(await exists(page, n)).toBe(true);
});

for (const [device, viewport] of [['computer', {width: 1280, height: 800}], ['phone', {width: 390, height: 844}]] as const) {
  test(`on a ${device}, the message about the last merge doesn't cover the buttons for the next one`, async ({page}) => {
    await page.setViewportSize(viewport);
    await start(page);
    await openList(page);
    const mergeButton = page.getByRole('button', {name: 'Merge words'});
    await set(page, 'zakalumba').getByRole('button', {name: /^Merge(\.\.\.)?$/}).click();
    await mergeButton.click();
    const message = page.locator('[data-sonner-toast]').filter({hasText: 'Merged zakalumba'});
    await expect(message).toBeVisible();

    await set(page, 'zabemila / zabemilo').getByRole('button', {name: /^Merge(\.\.\.)?$/}).click();
    await expect(mergeButton).toBeEnabled();
    await expect(message).toBeVisible();
    // It slides there
    await expect.poll(async () => {
      const [{y, height}, buttons] = [(await message.boundingBox())!, (await mergeButton.boundingBox())!];
      return buttons.y - (y + height);
    }).toBeGreaterThan(0);
    await mergeButton.click();
    await expect(page.getByText('Merged zabemil')).toBeVisible();
  });
}

test('merges a pair, comes back to the next set, and undo brings the set back', async ({page}) => {
  await start(page);
  await openList(page);
  await set(page, 'zakalumba').getByRole('button', {name: 'Merge', exact: true}).click();
  await expect(page.getByRole('heading', {name: 'Merge words'})).toBeFocused();
  await page.getByRole('button', {name: 'Merge words'}).click();

  await expect(page.getByText('Merged zakalumba')).toBeVisible();
  await expect(page.getByRole('heading', {name: 'zatali', exact: true})).toBeFocused();
  await expect(set(page, 'zakalumba')).toHaveCount(0);
  await expect(tab(page, 'To check')).toContainText('3');
  expect([await exists(page, 1), await exists(page, 2)].filter(there => there)).toHaveLength(1);

  await page.getByRole('button', {name: 'Undo'}).click();
  await expect(set(page, 'zakalumba')).toBeVisible();
  await expect(page.getByRole('heading', {name: 'Possible duplicates'})).toBeVisible();
});

test('Cancel and Back lead to the same set, and leaving the list takes one step', async ({page}) => {
  await start(page);
  await openList(page);
  await set(page, 'zakoba / zakóba').getByRole('button', {name: 'Merge', exact: true}).click();
  await expect(page.getByRole('heading', {name: 'Merge words'})).toBeFocused();
  await page.locator('footer').getByRole('button', {name: 'Cancel'}).click();
  await expect(page.getByRole('heading', {name: 'zakoba / zakóba'})).toBeFocused();

  await set(page, 'zabemila / zabemilo').getByRole('button', {name: 'Merge', exact: true}).click();
  await expect(page.getByRole('heading', {name: 'Merge words'})).toBeFocused();
  await page.goBack();
  await expect(page.getByRole('heading', {name: 'zabemila / zabemilo'})).toBeFocused();
  await page.goBack();
  await expect(page).toHaveURL(/\/browse/);
});

test('a set of three is merged pair by pair, and only the two that were checked', async ({page}) => {
  await start(page);
  await openList(page);
  const three = set(page, 'zatali');
  await three.getByRole('button', {name: 'Merge', exact: true}).click();
  // Nothing was checked
  await expect(three.getByRole('alert')).toHaveText('Select the two that are the same word.');
  await expect(three.getByRole('checkbox').first()).toBeFocused();
  await three.getByRole('checkbox').nth(0).click();
  await three.getByRole('checkbox').nth(1).click();
  await three.getByRole('checkbox').nth(2).click();
  await three.getByRole('button', {name: 'Merge', exact: true}).click();
  await expect(three.getByRole('checkbox').first()).toBeFocused();
  await three.getByRole('checkbox').nth(1).click();
  await three.getByRole('button', {name: 'Merge', exact: true}).click();
  await expect(page.getByText(/zatali[₁₃] stays\. zatali[₁₃] becomes part of it\./)).toBeVisible();
  await page.getByRole('button', {name: 'Merge words'}).click();

  // The rest is a set of two now
  await expect(page.getByRole('heading', {name: 'zatali', exact: true})).toBeFocused();
  await expect(three.getByTestId('duplicate-word')).toHaveCount(2);
  await expect(three).toContainText('to run');
  await expect(three.getByRole('checkbox')).toHaveCount(0);
  expect(await exists(page, 4)).toBe(true);
});

test('"Not duplicates" and "Later" can be undone, are remembered, and change no word', async ({page}) => {
  await start(page);
  const before = await page.evaluate(() => window.__PLAYWRIGHT_UTILS__.demoApi.getEntries({count: 100, offset: 0} as never));
  await openList(page);
  await set(page, 'zakalumba').getByRole('button', {name: 'Not duplicates'}).click();
  const decided = page.getByTestId('duplicate-decided');
  await expect(decided).toContainText('zakalumba · Marked as not duplicates');
  await expect(decided.getByRole('button', {name: 'Undo'})).toBeFocused();
  await expect(tab(page, 'Not duplicates')).toContainText('1');
  await page.keyboard.press('Enter');
  await expect(set(page, 'zakalumba').getByRole('button', {name: 'Not duplicates'})).toBeFocused();
  await expect(tab(page, 'Not duplicates')).toContainText('0');

  await set(page, 'zakalumba').getByRole('button', {name: 'Not duplicates'}).click();
  await set(page, 'zatali').getByRole('button', {name: 'Later'}).click();
  await expect(tab(page, 'To check')).toContainText('2');
  await expect(decided).toHaveCount(2);

  // A reload starts a new demo project, but the device remembers
  await page.reload();
  await start(page);
  await openList(page);
  await expect(sets(page).getByRole('heading')).toHaveText(['zabemila / zabemilo', 'zakoba / zakóba']);
  await tab(page, 'Later').click();
  await expect(sets(page).getByRole('heading')).toHaveText(['zatali']);
  // Undo puts it back here, not under "To check"
  await set(page, 'zatali').getByRole('button', {name: 'Check again'}).click();
  await expect(tab(page, 'Later')).toContainText('0');
  await decided.getByRole('button', {name: 'Undo'}).click();
  await expect(tab(page, 'Later')).toContainText('1');
  await tab(page, 'Not duplicates').click();
  await expect(sets(page).getByRole('heading')).toHaveText(['zakalumba']);
  await expect(set(page, 'zakalumba').getByRole('button', {name: 'Merge', exact: true})).toHaveCount(0);
  await set(page, 'zakalumba').getByRole('button', {name: 'Check again'}).click();
  await tab(page, 'To check').click();
  await expect(sets(page).getByRole('heading')).toHaveText(['zakalumba', 'zabemila / zabemilo', 'zakoba / zakóba']);
  expect(await page.evaluate(() => window.__PLAYWRIGHT_UTILS__.demoApi.getEntries({count: 100, offset: 0} as never))).toEqual(before);
});

test('a decided set comes back when a word joins, and follows edits and deletes at once', async ({page}) => {
  await start(page);
  await openList(page);
  await set(page, 'zakalumba').getByRole('button', {name: 'Not duplicates'}).click();
  await tab(page, 'Not duplicates').click();
  await expect(set(page, 'zakalumba')).toBeVisible();
  await tab(page, 'To check').click();
  await page.evaluate(entry => window.__PLAYWRIGHT_UTILS__.demoApi.createEntry(entry, {includeComplexFormsAndComponents: true, autoAddMainPublication: false}), word(10, 'zakalumba', 'elder'));
  await expect(set(page, 'zakalumba').getByTestId('duplicate-word')).toHaveCount(3);
  await page.evaluate(ids => Promise.all(ids.map(id => window.__PLAYWRIGHT_UTILS__.demoApi.deleteEntry(id))), [id(10), id(8)]);
  await expect(set(page, 'zakalumba')).toHaveCount(0);
  await expect(set(page, 'zabemila / zabemilo')).toHaveCount(0);
});

test('a decision that could not be saved is not shown as made', async ({page}) => {
  await start(page);
  await openList(page);
  await page.evaluate(() => {
    Storage.prototype.setItem = () => { throw new Error('full'); };
  });
  await set(page, 'zakalumba').getByRole('button', {name: 'Not duplicates'}).click();
  await expect(page.getByTestId('duplicate-decided')).toHaveCount(0);
  await expect(set(page, 'zakalumba')).toBeVisible();
  await expect(tab(page, 'Not duplicates')).toContainText('0');
});

test('a word opens for a closer look, and is compared again after an edit', async ({page}) => {
  await start(page);
  await openList(page);
  await set(page, 'zakoba / zakóba').getByTestId('duplicate-word').first().click();
  const form = page.getByRole('dialog').getByRole('textbox').first();
  await expect(form).toHaveValue('zakoba');
  await page.keyboard.press('Escape');
  await expect(page.getByRole('dialog')).toHaveCount(0);
  await expect(set(page, 'zakoba / zakóba')).toBeVisible();

  await set(page, 'zakoba / zakóba').getByTestId('duplicate-word').first().click();
  await form.fill('something else');
  await page.getByRole('button', {name: 'Save'}).click();
  await expect(set(page, 'zakoba / zakóba')).toHaveCount(0);
  await expect(sets(page)).toHaveCount(3);
});

test('works with the keyboard only', async ({page}) => {
  await start(page);
  await openList(page);
  await tabTo(page, set(page, 'zakalumba').getByRole('button', {name: 'Later'}));
  await page.keyboard.press('Enter');
  await expect(page.getByTestId('duplicate-decided').getByRole('button', {name: 'Undo'})).toBeFocused();
  await tabTo(page, set(page, 'zatali').getByRole('checkbox').nth(0));
  await page.keyboard.press('Space');
  await tabTo(page, set(page, 'zatali').getByRole('checkbox').nth(2));
  await page.keyboard.press('Space');
  await tabTo(page, set(page, 'zatali').getByRole('button', {name: 'Merge', exact: true}));
  await page.keyboard.press('Enter');
  await expect(page.getByRole('heading', {name: 'Merge words'})).toBeFocused();
  await tabTo(page, page.getByRole('button', {name: 'Merge words'}));
  await page.keyboard.press('Enter');
  await expect(page.getByRole('heading', {name: 'zatali', exact: true})).toBeFocused();
});

async function tabTo(page: Page, target: ReturnType<Page['getByRole']>) {
  for (let i = 0; i < 40; i++) {
    if (await target.evaluate(el => el === document.activeElement)) return;
    await page.keyboard.press('Tab');
  }
  await expect(target).toBeFocused();
}

test('works on a phone without scrolling sideways', async ({page}) => {
  await page.setViewportSize({width: 390, height: 800});
  await start(page, [...words(), word(11, 'zanamakobelitulawesimanyoka'.repeat(2), 'x'), word(12, 'zanamakobelitulawesimanyoka'.repeat(2), 'y')]);
  await openList(page);
  await expect(sets(page)).toHaveCount(5);
  const tooWide = () => page.evaluate(() => [...document.querySelectorAll('[data-testid="duplicate-set"], [data-testid="duplicate-set"] *')]
    .filter(el => el.getBoundingClientRect().right > window.innerWidth).length);
  expect(await tooWide()).toBe(0);
  for (const button of await set(page, 'zakalumba').getByRole('button').all()) {
    expect((await button.boundingBox())!.height).toBeGreaterThanOrEqual(43);
  }
  await set(page, 'zakalumba').getByRole('button', {name: 'Merge', exact: true}).click();
  await page.getByRole('button', {name: 'Merge words'}).click();
  await expect(sets(page)).toHaveCount(4);
});

test('is not there when merging is not offered, or the project is read-only', async ({page}) => {
  await start(page);
  const link = page.getByRole('button', {name: 'Possible duplicates'});
  await expect(link).toBeVisible();
  await page.evaluate(() => window.__PLAYWRIGHT_UTILS__.setMerging(false));
  await expect(link).toHaveCount(0);
  await page.evaluate(() => window.__PLAYWRIGHT_UTILS__.setMerging(true));
  await expect(link).toBeVisible();
  await page.evaluate(() => window.__PLAYWRIGHT_UTILS__.setWrite(false));
  await expect(link).toHaveCount(0);
});

test('shows how far it is, and tries again after an error', async ({page}) => {
  await start(page);
  await page.evaluate(() => {
    const {demoApi} = window.__PLAYWRIGHT_UTILS__;
    const read = demoApi.getEntryOutlines.bind(demoApi);
    let calls = 0;
    demoApi.getEntryOutlines = async (offset, count) => {
      await new Promise(resolve => setTimeout(resolve, 1000));
      if (calls++ === 0) throw new Error('not now');
      return read(offset, count);
    };
  });
  await page.getByRole('button', {name: 'Possible duplicates'}).click();
  await expect(page.getByRole('progressbar', {name: 'Comparing all words...'})).toBeVisible();
  await page.getByRole('button', {name: 'Try again'}).click();
  await expect(sets(page)).toHaveCount(4);
  await expect(page.getByRole('progressbar')).toHaveCount(0);
});
