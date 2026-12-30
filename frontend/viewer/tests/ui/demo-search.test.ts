import {expect, test} from '@playwright/test';
import type {MorphTypeKind} from '$lib/dotnet-types';
import {DemoProjectPage} from './demo-project.page';

/** The demo project answers like the real backend, or faults in the list stay hidden, or are seen that aren't there. */
test('the demo project filters by morph type and puts the best match first', async ({page}) => {
  const projectPage = new DemoProjectPage(page);
  await projectPage.goto();
  await projectPage.api.createEntryWithForms({seh: 'qpatamba'});
  await projectPage.api.createEntryWithForms({seh: 'patqlonger'});
  await projectPage.api.createEntryWithForms({seh: 'patq'});
  await projectPage.api.createEntryWithForms({seh: 'patqa'}, 'Prefix' as MorphTypeKind);

  await projectPage.entriesList.searchInput.fill('patq');
  const rows = projectPage.entriesList.entryRows.filter({hasNotText: 'Add to dictionary'});
  await expect(rows).toHaveCount(2);
  await expect(rows.first()).toContainText('patq');
  await expect(rows.first()).not.toContainText('longer');

  await page.getByRole('button', {name: 'Toggle filters'}).click();
  await page.locator('p').filter({hasText: 'This view shows only whole words'}).getByRole('button', {name: 'Show all'}).click();
  await page.keyboard.press('Escape');
  await expect(rows).toHaveCount(3);
  await expect(rows.nth(1)).toContainText('patqa-');
});
