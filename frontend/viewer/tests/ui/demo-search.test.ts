import {expect, test} from '@playwright/test';
import type {MorphTypeKind} from '$lib/dotnet-types';
import {DemoProjectPage} from './demo-project.page';

/** The demo project answers like the real backend, or faults in the list stay hidden, or are seen that aren't there. */
test('the demo project filters by morph type and puts the best match first', async ({page}) => {
  const projectPage = new DemoProjectPage(page);
  await projectPage.goto();
  await projectPage.api.createEntryWithForms({seh: 'apatq'});
  await projectPage.api.createEntryWithForms({seh: 'patqlonger'});
  await projectPage.api.createEntryWithForms({seh: 'patq'});
  await projectPage.api.createEntryWithForms({seh: 'patqa'}, 'Prefix' as MorphTypeKind);

  await projectPage.entriesList.searchInput.fill('patq');
  const rows = projectPage.entriesList.entryRows.filter({hasNotText: 'Add to dictionary'});
  // By the alphabet, the one that only contains it would be first
  await expect(rows).toHaveText([/^\s*patq(?!longer)/, /^\s*patqlonger/, /^\s*apatq/]);

  await page.getByRole('button', {name: 'Toggle filters'}).click();
  await page.locator('p').filter({hasText: 'This view shows only whole words'}).getByRole('button', {name: 'Show all'}).click();
  await page.keyboard.press('Escape');
  await expect(rows).toHaveCount(4);
  await expect(rows.nth(1)).toContainText('patqa-');
});

test('the demo project puts exact glosses first', async ({page}) => {
  const projectPage = new DemoProjectPage(page);
  await projectPage.goto();
  // in the wanted order; the shorter the word, the later it should be
  const glosses = {ddddd: 'patq', cccc: 'p\u00E1tq', bbbb: 'hut; patq', ccc: 'to patq', aa: 'patqs', a: 'the longer patq'};
  for (const [word, gloss] of Object.entries(glosses).reverse()) await projectPage.api.createEntryWithForms({seh: word}, undefined, gloss);

  await projectPage.entriesList.searchInput.fill('patq');
  const rows = projectPage.entriesList.entryRows.filter({hasNotText: 'Add to dictionary'});
  await expect(rows).toHaveText(Object.keys(glosses).map(word => new RegExp(`^\\s*${word}(?!${word[0]})`)));
});
