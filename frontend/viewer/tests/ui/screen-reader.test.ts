import {readFileSync} from 'node:fs';
import {createRequire} from 'node:module';
import {expect, test, type Page} from '@playwright/test';
import type Axe from 'axe-core';

import type {ICreateEntryOptions} from '$lib/dotnet-types';
import {DemoProjectPage} from './demo-project.page';
import {fakeProject, loggedIn, loggedOut, openHome, otherServer} from './home-fakes';

// Both engines show the same page, and only Chromium can be asked for the names that it gives to screen readers.
test.skip(({browserName}) => browserName !== 'chromium');

const axeSource = readFileSync(createRequire(import.meta.url).resolve('axe-core/axe.min.js'), 'utf8');

/** Rule → the elements that may break it, and why */
const KNOWN: Record<string, {selector: string; reason: string}[]> = {
  'nested-interactive': [{selector: '[data-slot="resizable-handle"]', reason: 'its small buttons are for the mouse, the arrow keys move the divider itself'}],
  'scrollable-region-focusable': [{selector: '[role="grid"] *', reason: 'the word list is one Tab stop: the grid takes the focus and hands it to a word'}],
  'aria-required-children': [{selector: '[role="grid"]', reason: 'the context menu puts an element with a tabindex around each word; the browser finds the rows all the same, see below'}],
};

async function expectNoViolations(page: Page, screen: string) {
  await page.evaluate(axeSource);
  const violations = await page.evaluate(async (known) => {
    const {axe} = window as unknown as {axe: typeof Axe};
    // a popover that is still growing has buttons that are too small
    await Promise.allSettled(document.getAnimations()
      .filter((animation) => animation.effect?.getComputedTiming().endTime !== Infinity)
      .map((animation) => animation.finished));
    const result = await axe.run(document, {
      resultTypes: ['violations'],
      // measured in every theme by a test of its own (#184)
      rules: {'color-contrast': {enabled: false}, 'aria-dialog-name': {enabled: true}},
      runOnly: ['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa', 'wcag22aa'],
    });
    const isKnown = (rule: string, node: Axe.NodeResult) =>
      known[rule]?.some(({selector}) => document.querySelector(node.target.join(' '))?.matches(selector));
    return result.violations.flatMap(({id, nodes}) =>
      nodes.filter((node) => !isKnown(id, node)).map((node) => `${id}: ${node.html.slice(0, 200)} ${node.failureSummary}`));
  }, KNOWN);
  expect(violations, screen).toEqual([]);
  // The space inside our Icon would be the name of its button
  await expect(page.locator('button > span[class*="i-mdi-"]:not([aria-hidden="true"], [role="img"])'), screen).toHaveCount(0);
}

/** What the browser tells a screen reader about the focused element. Playwright's own names leave out spaces. */
async function focused(page: Page) {
  const session = await page.context().newCDPSession(page);
  const {result} = await session.send('Runtime.evaluate', {expression: 'document.activeElement'});
  const {nodes} = await session.send('Accessibility.getPartialAXTree', {objectId: result.objectId, fetchRelatives: true});
  await session.detach();
  const text = (value?: {value?: unknown}) => typeof value?.value === 'string' ? value.value : '';
  const [element, ...others] = nodes;
  return {
    role: text(element.role),
    name: text(element.name),
    description: text(element.description),
    groups: others.filter((node) => text(node.role) === 'group').map((node) => text(node.name)),
  };
}

const newWord = (page: Page) => page.getByRole('button', {name: /^New( Word)?$/i}).first();

for (const {device, viewport} of [
  {device: 'desktop', viewport: {width: 1280, height: 720}},
  {device: 'phone', viewport: {width: 390, height: 844}},
]) {
  test(`the main screens follow the automatic accessibility rules (${device})`, async ({page}) => {
    test.slow(); // many screens in one test, so that the app loads once
    await page.setViewportSize(viewport);
    const project = new DemoProjectPage(page);
    await project.goto();
    await expectNoViolations(page, 'word list');

    await newWord(page).click();
    await expect(page.getByRole('dialog')).toBeVisible();
    await expectNoViolations(page, 'new word');
    await page.keyboard.press('Escape');
    await expect(page.getByRole('dialog')).toBeHidden();

    await page.getByRole('button', {name: 'Toggle filters'}).click();
    const filters = page.getByRole('heading', {name: 'Filters'});
    await expect(filters).toBeVisible();
    for (const name of [/^Semantic domain /, /^Part of speech /, /^Publication /])
      await expect(page.getByRole('combobox', {name})).toBeVisible();
    await expectNoViolations(page, 'filters');
    await page.keyboard.press('Escape');
    await expect(filters).toBeHidden();

    await project.entriesList.entryRows.first().click();
    await expect(page.getByRole('textbox', {name: 'Gloss Eng'}).first()).toBeVisible();
    // Never the word: a title shows in the taskbar and in shared screens
    await expect(page).toHaveTitle('Sena 3 - FieldWorks Lite');
    await expectNoViolations(page, 'word');

    for (const [view, text] of [['dashboard', 'Next milestone'], ['tasks', 'Tasks'], ['add-words', 'Add words'], ['duplicates', 'Possible duplicates']]) {
      await page.evaluate((view) => { // without loading the app again
        history.pushState({}, '', `/testing/project-view/${view}`);
        window.dispatchEvent(new PopStateEvent('popstate'));
      }, view);
      await expect(page.getByRole('main').getByText(text).first()).toBeVisible();
      await expectNoViolations(page, view);
    }
  });
}

test('the home screen follows the automatic accessibility rules', async ({page}) => {
  await page.setViewportSize({width: 390, height: 844});
  await openHome(page, {
    local: [fakeProject('One'), fakeProject('Two', {crdt: false, fwdata: true})],
    remote: {lexbox: [fakeProject('Three')]},
    servers: [loggedIn, {...loggedOut, server: otherServer, displayName: 'Other'}],
  });
  await expect(page.getByRole('button', {name: 'Three'})).toBeVisible();
  await expect(page.getByRole('heading', {level: 1})).toHaveText('Dictionaries');
  await expectNoViolations(page, 'home');
});

test('a word in the list, a field and its meaning say what they are', async ({page}) => {
  const project = new DemoProjectPage(page);
  await project.goto();
  // Only the rows in sight exist, so the list says how many there are, and each row which one it is
  await project.entriesList.scrollToEnd();
  const last = await project.entriesList.entryRows.last().getAttribute('aria-rowindex');
  expect(Number(last)).toBeGreaterThan(1000);
  await expect(project.entriesList.table).toHaveAttribute('aria-rowcount', last!);
  await project.entriesList.scrollToPercent(0);

  const row = project.entriesList.entryRows.filter({hasText: 'to cross a body of water'}).first();
  await row.focus();
  expect(await focused(page)).toMatchObject({role: 'row', name: 'ambuka to cross a body of water Verb'});

  const number = Number(await row.getAttribute('aria-rowindex'));
  await row.press('ArrowDown');
  await expect(page.locator(':focus')).toHaveAttribute('aria-rowindex', String(number + 1));
  await page.keyboard.press('ArrowUp');
  await expect(row).toBeFocused();

  await row.press('Enter');
  const gloss = page.getByRole('textbox', {name: 'Gloss Eng'}).first();
  await gloss.focus();
  expect(await focused(page)).toMatchObject({name: 'Gloss Eng', description: 'English (en)', groups: ['Meaning 1']});
  await page.getByRole('textbox', {name: 'Definition Eng'}).first().focus();
  expect(await focused(page)).toMatchObject({name: 'Definition Eng', description: 'English (en)'});
});

test('the texts of a dictionary preview do not run together', async ({page}) => {
  const project = new DemoProjectPage(page);
  await project.goto();
  await page.locator('button:has(.i-mdi-layers)').first().click();
  await page.getByRole('tab', {name: 'Preview'}).click();
  await page.keyboard.press('Escape');
  await expect(project.entriesList.entryRows.first()).toContainText('a building for dwelling');
  await project.entriesList.entryRows.first().focus();
  expect((await focused(page)).name).toContain('nyumba Noun Eng house; a building for dwelling Por casa;');
});

test('the focus stays where it was when a new word is refused', async ({page}) => {
  await new DemoProjectPage(page).goto();
  await newWord(page).press('Enter');
  const gloss = page.getByRole('dialog').getByRole('textbox', {name: 'Gloss Eng'});
  await gloss.press('Enter');
  await expect(page.getByText('Word or Display as is required').or(page.getByText('Lexeme form is required'))).toBeVisible();
  await expect(gloss).toBeFocused();
  const add = page.getByRole('dialog').getByRole('button', {name: /^Add (Word|Entry)/i});
  await add.press('Enter');
  await page.waitForFunction(() => document.activeElement !== document.body);
  await expect(add).toBeFocused();
});

test('the focus goes to the recording when it is stopped', async ({page}) => {
  await page.addInitScript(() => {
    navigator.mediaDevices.getUserMedia = () => {
      const context = new AudioContext();
      const tone = context.createOscillator();
      const destination = context.createMediaStreamDestination();
      tone.connect(destination);
      tone.start();
      return Promise.resolve(destination.stream);
    };
  });
  const project = new DemoProjectPage(page);
  await project.goto();
  await project.entriesList.entryRows.first().click();
  await page.locator('[data-field-id="lexemeForm"] button:has([class*="i-mdi-microphone"])').first().press('Enter');
  const dialog = page.getByRole('dialog');
  await dialog.locator('button:has([class*="i-mdi-microphone"])').press('Enter');
  await expect(dialog.getByText(/^Recording|^\d\d[.:]\d\d/)).toBeVisible();
  await page.waitForTimeout(500); // something to play
  await page.keyboard.press('Enter');
  await expect(dialog.getByRole('button', {name: 'Save audio'})).toBeEnabled();
  await expect(dialog.locator('button:has(.i-mdi-pause, .i-mdi-play)')).toBeFocused();
});

test('the word that stays can be found and heard in the merge picker', async ({page}) => {
  const project = new DemoProjectPage(page);
  await project.goto();
  await project.entriesList.entryRows.filter({hasText: 'good'}).first().click();
  await page.getByRole('button', {name: 'More options'}).click();
  await page.getByRole('menuitem', {name: 'Merge with another word'}).click();
  const dialog = page.getByRole('dialog');
  await dialog.getByPlaceholder('Find word...').fill('nzakazi');
  await expect(dialog.getByRole('status')).toHaveText(/^\d+ results?$/);
  await page.keyboard.press('ArrowDown');
  await expect(dialog.getByRole('row').first()).toBeFocused();
  expect((await focused(page)).name).toContain('nzakazi');
});

test('bringing back a deleted word puts the focus on it', async ({page}) => {
  const project = new DemoProjectPage(page);
  await project.goto();
  await project.entriesList.entryRows.filter({hasText: 'good'}).first().click();
  await page.getByRole('button', {name: 'More options'}).press('Enter');
  await page.getByRole('menuitem', {name: 'Delete word'}).press('Enter');
  await page.getByRole('alertdialog').getByRole('button', {name: 'Delete word'}).press('Enter');
  const restore = page.getByRole('button', {name: 'Restore'});
  await restore.press('Enter');
  await expect(restore).toBeHidden();
  await expect(page.getByRole('group', {name: 'adidi'})).toBeFocused();
});

test('a word that somebody else brings back takes no focus from a dialog', async ({page}) => {
  const projectPage = new DemoProjectPage(page);
  await projectPage.goto();
  const {id} = await projectPage.api.createEntryWithForms({seh: 'qgone'});
  await projectPage.selectEntryByFilter('qgone');
  const entry = await page.evaluate(id => window.__PLAYWRIGHT_UTILS__.demoApi.getEntry(id), id);
  await page.evaluate(id => window.__PLAYWRIGHT_UTILS__.demoApi.deleteEntry(id), id);
  const deleted = page.getByText(/This word was deleted/);
  await expect(deleted).toBeVisible();

  await page.getByText('Add to dictionary').click();
  const word = page.getByRole('dialog', {name: 'New word'}).locator('[data-field-id="lexemeForm"] input').first();
  await word.click();
  await page.evaluate(entry => window.__PLAYWRIGHT_UTILS__.demoApi.createEntry(entry!, {} as ICreateEntryOptions), entry);
  await expect(deleted).toBeHidden();
  await page.waitForTimeout(300); // nothing should happen
  await expect(word).toBeFocused();
});

test('the focus stays on the view in the sidebar, and goes to a task, to its word, and back', async ({page}) => {
  await new DemoProjectPage(page).goto();
  const tasks = page.getByRole('button', {name: /^Tasks/});
  const main = page.getByRole('main');
  await tasks.press('Enter');
  await expect(main.getByText('Tasks').first()).toBeVisible();
  await expect(tasks).toHaveAttribute('aria-current', 'page');
  await expect(tasks).toBeFocused();

  await main.getByRole('button', {name: /^Part of speech/}).press('Enter');
  await expect(main.getByRole('heading', {name: 'Part of speech', level: 1})).toBeFocused();

  await main.getByRole('row', {name: /^anji/}).press('Enter');
  await expect(page.getByRole('dialog')).toBeVisible();
  await expect(page.getByRole('combobox', {name: /^Part of speech/})).toBeFocused();
  // Nothing else says which word and meaning it is about
  expect((await focused(page)).groups[0]).toMatch(/^anji 1 · Interrogative Eng what\?.* Meaning 2$/);
  await expectNoViolations(page, 'word of a task');
  await page.keyboard.press('Escape');
  await expect(page.getByRole('dialog')).toBeHidden();

  await main.getByRole('button', {name: 'Back to tasks'}).press('Enter');
  await expect(page.locator(':focus')).toContainText('Part of speech');
});

test('the focus stays in the box after a reply to a comment, and goes to the resolved ones', async ({page}) => {
  const project = new DemoProjectPage(page);
  await project.goto();
  await page.evaluate(() => window.__PLAYWRIGHT_UTILS__.enableComments());
  await project.entriesList.entryRows.first().click();
  await page.locator('header').getByRole('button', {name: 'Comments', exact: true}).click();
  await page.getByRole('button', {name: 'Start a conversation'}).click();
  await page.keyboard.type('Is this right?');
  await page.keyboard.press('Control+Enter');
  const reply = page.getByPlaceholder('Reply...');
  await reply.fill('Yes');
  await reply.press('Control+Enter');
  await expect(page.getByRole('article')).toHaveCount(2);
  await expect(reply).toHaveValue('');
  await expect(reply).toBeFocused();
  await expectNoViolations(page, 'comments'); // such as a button in the button that opens a conversation
  await expect(page.getByRole('button', {name: /: Is this right\?$/, expanded: true})).toBeVisible();
  await page.getByRole('button', {name: 'Resolve'}).press('Enter');
  await expect(page.getByRole('button', {name: '1 resolved'})).toBeFocused();
});

test('closing a word on a phone puts the focus on it in the list', async ({page}) => {
  await page.setViewportSize({width: 390, height: 844});
  const project = new DemoProjectPage(page);
  await project.goto();
  await project.entriesList.entryRows.filter({hasText: 'good'}).first().press('Enter');
  await page.getByRole('main').getByRole('button', {name: /^(Back|Close)/}).first().press('Enter');
  await expect(project.entriesList.selectedEntry).toBeFocused();
});

test('down goes from the search box to the words that can be linked', async ({page}) => {
  const project = new DemoProjectPage(page);
  await project.goto();
  await project.entriesList.entryRows.filter({hasText: 'good'}).first().click();
  await page.locator('[data-field-id="components"]').first().getByRole('button', {name: /component/i}).click();
  const dialog = page.getByRole('dialog');
  await dialog.getByPlaceholder('Find word...').fill('nzakazi');
  const result = dialog.getByRole('row', {name: /nzakazi/}).first();
  await expect(result).toBeVisible();
  await page.keyboard.press('ArrowDown');
  await expect(result).toBeFocused();
});
