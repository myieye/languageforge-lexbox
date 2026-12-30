import {expect, test} from '@playwright/test';
import type {IEntry} from '$lib/dotnet-types';
import {DemoProjectPage} from './demo-project.page';

for (const viewport of [{width: 1280, height: 720}, {width: 390, height: 780}]) {
  test(`the preview of a word with many meanings leaves room for the fields at ${viewport.width}px`, async ({page}) => {
    await page.setViewportSize(viewport);
    const projectPage = new DemoProjectPage(page);
    await projectPage.goto();
    const {entryId} = await projectPage.api.getEntryWithEnglishGloss();
    await page.evaluate(async (id) => {
      const {demoApi} = window.__PLAYWRIGHT_UTILS__;
      const entry = structuredClone(await demoApi.getEntry(id))!;
      await demoApi.createEntry({
        ...entry, id: crypto.randomUUID(), lexemeForm: {seh: 'manymeanings'}, citationForm: {}, components: [], complexForms: [],
        senses: Array.from({length: 20}, (_, i) => ({...entry.senses[0], id: crypto.randomUUID(), definition: {}, exampleSentences: [], gloss: {en: `meaning ${i}`}})),
      }, {autoAddMainPublication: false} as never);
    }, entryId);
    const firstField = page.locator('[data-field-id="lexemeForm"]').first();
    const showAll = page.getByRole('button', {name: 'Show all'});

    await projectPage.selectEntryByFilter('manymeanings');
    await expect(showAll).toBeVisible();
    await expect(firstField).toBeInViewport();
    const last = page.locator('a[href$="#sense20"]');
    await expect(last).not.toBeInViewport();

    await showAll.click();
    await last.scrollIntoViewIfNeeded();
    await expect(last).toBeInViewport();
    await page.getByRole('button', {name: 'Show less'}).click();
    await expect(showAll).toBeFocused();
    await expect(showAll).toBeInViewport();
    await expect(last).not.toBeInViewport();
  });
}

test('a short preview has no button to open it', async ({page}) => {
  const projectPage = new DemoProjectPage(page);
  await projectPage.goto();
  const {headword} = await projectPage.api.getEntryWithEnglishGloss();
  await projectPage.selectEntryByFilter(headword);
  await expect(page.getByLabel('Toggle pinned')).toBeAttached();
  await expect(page.getByRole('button', {name: 'Show all'})).toBeHidden();
});
