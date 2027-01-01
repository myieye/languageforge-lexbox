import {expect, test, type Locator, type Page} from '@playwright/test';

import type {IEntry} from '$lib/dotnet-types';
import {DemoProjectPage} from './demo-project.page';

type Change = 'first-sense-last' | 'last-sense-first' | 'reverse-examples' | 'reverse-translations' | 'add-sense-in-front' | 'delete-sense-in-front' | 'delete-last-sense';

/** The demo takes 300 ms to load an entry. */
const refreshMs = 500;

let projectPage: DemoProjectPage;
let entryId: string;
let pageErrors: string[];

/** Three senses with two examples with two translations each; the texts are numbered: gloss-1, sentence-1-2, translation-1-2-1... */
test.beforeEach(async ({page}) => {
  pageErrors = [];
  page.on('pageerror', (error) => {
    if (!error.message.includes('ResizeObserver loop')) pageErrors.push(error.message);
  });
  page.on('console', (message) => {
    if (message.text().includes('Expected parent value')) pageErrors.push(message.text());
  });
  projectPage = new DemoProjectPage(page);
  await projectPage.goto();
  entryId = await projectPage.api.getEntryIdAtIndex(1);
  await page.evaluate(async (entryId) => {
    const api = window.__PLAYWRIGHT_UTILS__.demoApi;
    const entry = (await api.getEntry(entryId))!;
    const rich = (ws: string, text: string) => ({[ws]: {spans: [{text, ws}]}});
    const senses = [1, 2, 3].map((n) => {
      const senseId = crypto.randomUUID();
      return {
        id: senseId, entryId, gloss: {en: `gloss-${n}`}, definition: rich('en', `definition-${n}`),
        partOfSpeechId: undefined, semanticDomains: [], pictures: [],
        exampleSentences: [1, 2].map((m) => ({
          id: crypto.randomUUID(), senseId, sentence: rich('seh', `sentence-${n}-${m}`), reference: undefined,
          translations: [1, 2].map((k) => ({id: crypto.randomUUID(), text: rich('en', `translation-${n}-${m}-${k}`)})),
        })),
      };
    });
    await api.updateEntry(entry, {...entry, senses});
  }, entryId);
  await projectPage.entriesList.selectEntryByIndex(1);
  await projectPage.entryView.waitForEntryLoaded();
});

function changeElsewhere(page: Page, ...changes: Change[]): Promise<void> {
  return page.evaluate(async ({entryId, changes, refreshMs}) => {
    const api = window.__PLAYWRIGHT_UTILS__.demoApi;
    for (const change of changes) {
      // Read and written at once, because the demo saves whole entries: an edit in between would be lost
      const before = (api as unknown as {_entries: IEntry[]})._entries.find((e) => e.id === entryId)!;
      const after = structuredClone(before);
      const {senses} = after;
      if (change === 'first-sense-last') senses.push(senses.shift()!);
      else if (change === 'last-sense-first') senses.unshift(senses.pop()!);
      else if (change === 'reverse-examples') senses.forEach((s) => s.exampleSentences.reverse());
      else if (change === 'reverse-translations') senses.forEach((s) => s.exampleSentences.forEach((e) => e.translations.reverse()));
      else if (change === 'delete-sense-in-front') senses.shift();
      else if (change === 'delete-last-sense') senses.pop();
      else senses.unshift({...structuredClone(senses[0]), id: crypto.randomUUID(), gloss: {en: 'gloss-new'}, definition: {en: {spans: [{text: 'definition-new', ws: 'en'}]}}, exampleSentences: []});
      await api.updateEntry(before, after);
      await new Promise((resolve) => setTimeout(resolve, refreshMs)); // so that each is shown
    }
  }, {entryId, changes, refreshMs});
}

async function getEntry(): Promise<IEntry> {
  return (await projectPage.api.getEntry(entryId)) as IEntry;
}

/** All texts by the id of what they belong to. */
async function savedTexts(): Promise<Record<string, unknown>> {
  const entry = await getEntry();
  return Object.fromEntries(entry.senses.flatMap((s) => [
    [s.id, [s.gloss.en, s.definition.en?.spans.map((span) => span.text)]],
    ...s.exampleSentences.flatMap((e) => [
      [e.id, e.sentence.seh?.spans.map((span) => span.text)],
      ...e.translations.map((t) => [t.id, t.text.en?.spans.map((span) => span.text)] as const),
    ] as const),
  ]));
}

/** The field that shows this text. An input's text isn't in the DOM, so it is marked to be found again after a move. */
async function field(page: Page, text: string): Promise<Locator> {
  const fields = page.locator('input:visible, [contenteditable="true"]:visible');
  await expect(page.getByRole('textbox').first()).toBeVisible();
  await expect.poll(() => fields.evaluateAll((els, text) => {
    const found = els.find((el) => (el instanceof HTMLInputElement ? el.value : el.textContent) === text);
    found?.setAttribute('data-test-typing', '');
    return !!found;
  }, text)).toBe(true);
  return page.locator('[data-test-typing]');
}

/** Puts the caret before the last two characters, so that a lost or moved caret shows in the text. */
async function typeBeforeEnd(page: Page, text: string): Promise<Locator> {
  const input = await field(page, text);
  await input.click();
  await page.keyboard.press('End');
  await page.keyboard.press('ArrowLeft');
  await page.keyboard.press('ArrowLeft');
  await page.keyboard.type('AB');
  return input;
}

/** The texts of the entry's rows are on screen in the order they are saved in, whatever was typed in them. */
async function expectShownInOrder(page: Page, prefix: string) {
  const start = (text: string) => text.replace(/[A-Z]/g, '');
  const entry = await getEntry();
  const texts = [...JSON.stringify(entry.senses).matchAll(/"([^"]+)"/g)].map((match) => start(match[1])).filter((text) => text.startsWith(prefix));
  await expect.poll(async () => (await page.locator('input:visible, [contenteditable="true"]:visible').evaluateAll((els) =>
    els.map((el) => (el instanceof HTMLInputElement ? el.value : el.textContent)))).map(start).filter((text) => text.startsWith(prefix))).toEqual(texts);
}

function withInsert(text: string, insert: string): string {
  return text.slice(0, -2) + insert + text.slice(-2);
}

async function expectSaved(before: Record<string, unknown>, text: string, newText: string) {
  const expected = JSON.parse(JSON.stringify(before).replace(`"${text}"`, `"${newText}"`)) as Record<string, unknown>;
  expect(expected).not.toEqual(before);
  await expect.poll(savedTexts).toEqual(expected);
}

const cases: [text: string, ...changes: Change[]][] = [
  ['gloss-1', 'first-sense-last'],
  ['gloss-2', 'first-sense-last'],
  ['gloss-3', 'last-sense-first'],
  ['definition-1', 'first-sense-last'],
  ['definition-3', 'last-sense-first'],
  ['sentence-1-1', 'reverse-examples'],
  ['sentence-1-2', 'reverse-examples'],
  ['sentence-1-1', 'first-sense-last'],
  ['sentence-3-2', 'last-sense-first'],
  ['sentence-1-1', 'first-sense-last', 'reverse-examples', 'reverse-examples'],
  ['translation-1-1-1', 'first-sense-last'],
  ['translation-1-1-1', 'reverse-translations'],
  ['translation-1-1-2', 'reverse-translations'],
  ['gloss-1', 'first-sense-last', 'first-sense-last'],
  ['definition-1', 'first-sense-last', 'last-sense-first', 'last-sense-first'],
  ['gloss-2', 'add-sense-in-front'],
  ['definition-2', 'add-sense-in-front', 'first-sense-last', 'first-sense-last'],
  ['gloss-2', 'delete-sense-in-front'],
  ['definition-2', 'delete-sense-in-front'],
];

for (const [text, ...changes] of cases) {
  test(`typing in ${text} goes on and is saved there after ${changes.join(', ')} elsewhere`, async ({page}) => {
    const input = await typeBeforeEnd(page, text);
    await changeElsewhere(page, ...changes);
    const before = await savedTexts();
    await expectShownInOrder(page, 'gloss-');
    await expectShownInOrder(page, 'sentence-');
    await expectShownInOrder(page, 'translation-');

    await expect(input).toBeFocused();
    await page.keyboard.type('CD');
    await page.keyboard.press('Tab');

    await expectSaved(JSON.parse(JSON.stringify(before).replace(withInsert(text, 'AB'), text)) as typeof before, text, withInsert(text, 'ABCD'));
    expect(pageErrors).toEqual([]);
  });
}

test('text typed before a move is saved without another key press', async ({page}) => {
  await typeBeforeEnd(page, 'gloss-1');
  const before = await savedTexts();
  await changeElsewhere(page, 'first-sense-last');
  await expectSaved(before, 'gloss-1', withInsert('gloss-1', 'AB'));
  expect(pageErrors).toEqual([]);
});

test('the caret goes to the end of a text that was shortened elsewhere while it was moved', async ({page}) => {
  const input = await field(page, 'definition-1');
  await input.click();
  await page.keyboard.press('End');
  await page.evaluate((entryId) => {
    const api = window.__PLAYWRIGHT_UTILS__.demoApi;
    const entry = (api as unknown as {_entries: IEntry[]})._entries.find((e) => e.id === entryId)!;
    const after = structuredClone(entry);
    after.senses.push(after.senses.shift()!);
    after.senses[2].definition.en.spans[0].text = 'def';
    return api.updateEntry(entry, after);
  }, entryId);
  await expect(input).toHaveText('def');
  await expect(input).toBeFocused();
  await page.keyboard.type('X');
  await expect(input).toHaveText('defX');
  expect(pageErrors).toEqual([]);
});

type Compose = (step: 'update' | 'commit', text: string) => Promise<void>;

/** Only Chromium lets a test drive an input method. Elsewhere, the events and changes to the page that one makes. */
async function startComposition(page: Page, input: Locator, browserName: string): Promise<Compose> {
  if (browserName === 'chromium') {
    const cdp = await page.context().newCDPSession(page);
    return async (step, text) => {
      if (step === 'commit') await cdp.send('Input.insertText', {text});
      else await cdp.send('Input.imeSetComposition', {text, selectionStart: text.length, selectionEnd: text.length});
    };
  }
  let composed = '';
  await input.dispatchEvent('compositionstart', {data: ''});
  return async (step, text) => {
    await input.evaluate((el, {step, text, length}) => {
      el.dispatchEvent(new CompositionEvent('compositionupdate', {data: text, bubbles: true}));
      if (el instanceof HTMLInputElement) {
        const caret = el.selectionStart!;
        el.setRangeText(text, caret - length, caret, 'end');
      } else {
        const {anchorNode, anchorOffset} = getSelection()!;
        if (!(anchorNode instanceof Text)) throw new Error('The caret is not in a text');
        anchorNode.replaceData(anchorOffset - length, length, text);
        getSelection()!.collapse(anchorNode, anchorOffset - length + text.length);
      }
      el.dispatchEvent(new InputEvent('input', {data: text, inputType: 'insertCompositionText', isComposing: true, bubbles: true}));
      if (step === 'commit') el.dispatchEvent(new CompositionEvent('compositionend', {data: text, bubbles: true}));
    }, {step, text, length: composed.length});
    composed = text;
  };
}

for (const text of ['gloss-1', 'definition-1']) {
  test(`a move waits for the composition in ${text}`, async ({page, browserName}) => {
    const input = await field(page, text);
    await input.click();
    await page.keyboard.press('End');
    const before = await savedTexts();
    const senseTitles = () => page.locator('[data-field-id="gloss"] input').evaluateAll((els) => els.map((el) => (el as HTMLInputElement).value).filter((v) => v.startsWith('gloss')));
    const compose = await startComposition(page, input, browserName);
    await compose('update', 'ㅎ');
    await changeElsewhere(page, 'first-sense-last');
    expect((await senseTitles())[0]).toContain('gloss-1');
    await compose('update', '하');
    await compose('commit', '한');
    await expect.poll(async () => (await senseTitles())[0]).toBe('gloss-2');
    await expect(input).toBeFocused();
    await page.keyboard.type('!');
    await page.keyboard.press('Tab');
    await expectSaved(before, text, `${text}한!`);
    expect(pageErrors).toEqual([]);
  });
}

test.describe('a first translation being typed', () => {
  let input: Locator;
  let exampleId: string;

  test.beforeEach(async ({page}) => {
    exampleId = await page.evaluate(async (entryId) => {
      const api = window.__PLAYWRIGHT_UTILS__.demoApi;
      const entry = (await api.getEntry(entryId))!;
      const example = entry.senses[0].exampleSentences[0];
      await api.updateEntry(entry, {...entry, senses: entry.senses.map((s, i) => i ? s : {...s, exampleSentences: [{...example, translations: []}, s.exampleSentences[1]]})});
      return example.id;
    }, entryId);
    input = page.locator('[data-field-id="translations"]').first().locator('[contenteditable="true"]').first();
    await expect(input).toHaveText('');
    await input.click();
    await page.keyboard.type('new-tAB');
    await input.evaluate((el) => el.setAttribute('data-test-typing', ''));
    input = page.locator('[data-test-typing]');
  });

  async function savedTranslations() {
    const examples = (await getEntry()).senses.flatMap((s) => s.exampleSentences);
    return examples.find((e) => e.id === exampleId)!.translations.map((t) => t.text.en?.spans.map((span) => span.text).join(''));
  }

  for (const change of ['first-sense-last', 'reverse-examples', 'delete-last-sense'] as const) {
    test(`goes on and is saved after ${change} elsewhere`, async ({page}) => {
      await changeElsewhere(page, change);
      await expectShownInOrder(page, 'gloss-');
      await expectShownInOrder(page, 'sentence-');
      await expect(input).toBeFocused();
      await page.keyboard.type('CD');
      await page.keyboard.press('Tab');
      await expect.poll(savedTranslations).toEqual(['new-tABCD']);
      expect(pageErrors).toEqual([]);
    });
  }

  for (const deleted of ['example', 'sense'] as const) {
    test(`is shown to copy after its ${deleted} was deleted elsewhere`, async ({page}) => {
      await page.evaluate(({entryId, deleted}) => {
        const api = window.__PLAYWRIGHT_UTILS__.demoApi;
        const entry = (api as unknown as {_entries: IEntry[]})._entries.find((e) => e.id === entryId)!;
        const after = structuredClone(entry);
        if (deleted === 'sense') after.senses.shift();
        else after.senses[0].exampleSentences.shift();
        return api.updateEntry(entry, after);
      }, {entryId, deleted});
      const message = page.locator('[data-sonner-toast]').filter({hasText: 'was removed or moved'});
      await expect(message).toHaveCount(1);
      await expect(message).toContainText('new-tAB');
      expect(JSON.stringify(await getEntry())).not.toContain('new-tAB');
      expect(pageErrors).toEqual([]);
    });
  }

  test('is saved beside one added elsewhere', async ({page}) => {
    await page.evaluate(({entryId, exampleId}) => {
      const api = window.__PLAYWRIGHT_UTILS__.demoApi;
      const entry = (api as unknown as {_entries: IEntry[]})._entries.find((e) => e.id === entryId)!;
      const after = structuredClone(entry);
      after.senses.flatMap((s) => s.exampleSentences).find((e) => e.id === exampleId)!.translations
        .push({id: crypto.randomUUID(), text: {en: {spans: [{text: 'theirs', ws: 'en'}]}}});
      return api.updateEntry(entry, after);
    }, {entryId, exampleId});
    await expect.poll(savedTranslations).toEqual(['theirs', 'new-tAB']);
    expect(pageErrors).toEqual([]);
  });
});
