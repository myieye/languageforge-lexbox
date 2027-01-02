import {expect, test, type Locator} from '@playwright/test';
import {DemoProjectPage} from './demo-project.page';
import type {IHistoryServiceJsInvokable} from '$lib/dotnet-types/generated-types/FwLiteShared/Services/IHistoryServiceJsInvokable';

const settled = (element: Locator) => element.evaluate(async (element) => {
  // Before the first frame it has no animation yet
  await new Promise(requestAnimationFrame);
  await Promise.all(element.getAnimations().map(animation => animation.finished));
});

/** Without scrolling to it first, as `click` would */
const isFree = (button: Locator) => button.evaluate((button) => {
  const {x, y, width, height} = button.getBoundingClientRect();
  return [0.1, 0.9].every(part => button.contains(document.elementFromPoint(x + width / 2, y + height * part)));
});

for (const [screen, viewport] of [
  ['a desktop', {width: 1280, height: 720}],
  ['a phone', {width: 360, height: 640}],
] as const) {
  test(`the buttons of a word can be pressed while a message is shown on ${screen}`, async ({page}) => {
    await page.setViewportSize(viewport);
    const projectPage = new DemoProjectPage(page);
    await projectPage.goto();
    await page.evaluate(() => {
      const {demoApi, setHistoryService} = window.__PLAYWRIGHT_UTILS__;
      const {supportedFeatures} = demoApi;
      demoApi.supportedFeatures = async () => ({...await supportedFeatures.call(demoApi), history: true});
      setHistoryService({getDeletedParts: () => Promise.resolve({senses: [], exampleSentences: []})} as unknown as IHistoryServiceJsInvokable);
    });
    const {id, headword} = await page.evaluate(async () => {
      const {demoApi} = window.__PLAYWRIGHT_UTILS__;
      const entry = structuredClone((await demoApi.getEntries())[0]);
      entry.id = crypto.randomUUID();
      entry.lexemeForm = {...entry.lexemeForm, seh: 'two-meanings'};
      entry.citationForm = {};
      const sense = entry.senses[0];
      entry.senses = ['first', 'second'].map(gloss => ({...sense, id: crypto.randomUUID(), entryId: entry.id, gloss: {en: gloss}, exampleSentences: [], pictures: []}));
      await demoApi.createEntry(entry, {includeComplexFormsAndComponents: true, autoAddMainPublication: false});
      return {id: entry.id, headword: 'two-meanings'};
    });
    await projectPage.selectEntryByFilter(headword);

    await page.getByRole('button', {name: 'Delete Meaning 2'}).click();
    await page.getByRole('alertdialog').getByRole('button', {name: /^Delete/}).click();
    const message = page.locator('[data-sonner-toast]').filter({hasText: 'Meaning deleted'});
    await expect(message.getByRole('button', {name: 'Restore'})).toBeVisible();
    await settled(message);

    const addMeaning = page.getByRole('button', {name: 'Add meaning', exact: true});
    const addExample = page.getByRole('button', {name: 'Add example', exact: true});
    await expect.poll(() => isFree(addMeaning)).toBe(true);
    await expect.poll(() => isFree(addExample)).toBe(true);
    await expect(message).toBeInViewport({ratio: 1});

    // Nothing moves under the finger when the message goes
    const before = await addMeaning.boundingBox();
    await message.getByRole('button', {name: 'Close toast'}).click();
    await expect(message).toHaveCount(0);
    expect(await addMeaning.boundingBox()).toEqual(before);
    await addMeaning.click();
    await expect(page.getByRole('dialog', {name: 'Add meaning'})).toBeVisible();
    expect(await page.evaluate(async (id) => (await window.__PLAYWRIGHT_UTILS__.demoApi.getEntry(id))!.senses.length, id)).toBe(1);
  });
}

test('a new word can be added from the list on a phone while a message is shown', async ({page}) => {
  await page.setViewportSize({width: 360, height: 640});
  await new DemoProjectPage(page).goto();
  const newWord = page.getByRole('button', {name: 'New', exact: true});
  await expect.poll(() => isFree(newWord)).toBe(true);
  await page.evaluate(() => window.postMessage({type: 'notification', message: 'Something happened'}, '*'));
  const message = page.locator('[data-sonner-toast]').filter({hasText: 'Something happened'});
  await expect(message).toBeVisible();
  await settled(message);
  await expect.poll(() => isFree(newWord)).toBe(true);
  await newWord.click();
  await expect(page.getByRole('dialog', {name: 'New Word'})).toBeVisible();
});
