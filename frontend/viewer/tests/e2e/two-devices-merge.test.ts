import {expect, expectSameEntry, test, type Device} from './helpers/device';
import {FieldWorksRepo} from './helpers/fieldworks-repo';
import {syncWithFieldWorks} from './helpers/project-operations';
import {lexboxServer, projectCode, testPassword, testUser} from './config';

const glosses = (entry?: {senses: {gloss: Record<string, string>}[]}) => entry?.senses.map(s => s.gloss['en']).sort();

/** Edits the first meaning on the screen, and waits until it's saved on this device */
async function editGloss(device: Device, entryId: string, gloss: string) {
  await device.projectPage.entryView.editGloss(gloss, 0, 'Eng');
  await expect.poll(async () => glosses(await device.getEntry(entryId))).toContain(gloss);
}

test('Merge and undo: what others edit meanwhile, offline and in FieldWorks, is kept everywhere', async ({manager, editor}) => {
  test.setTimeout(10 * 60_000);
  const word = `twin${Date.now()}`;
  const stays = await manager.createEntry({lexemeForm: {seh: word}, senses: [{gloss: {en: 'stays'}}]} as object);
  const goes = await manager.createEntry({lexemeForm: {seh: word}, senses: [{gloss: {en: 'goes'}}]} as object);

  // Nobody presses anything on the other device: Lexbox tells it about new words
  await editor.projectPage.entriesList.filterByText(word);
  await expect(editor.projectPage.entriesList.entryRows).toHaveCount(2);

  await editor.openEntry(goes.id);
  editor.network.cut();
  await editGloss(editor, goes.id, 'goes, edited offline');

  await manager.openEntry(goes.id);
  await manager.page.locator('header button').filter({has: manager.page.locator('.i-mdi-dots-vertical')}).click();
  await manager.page.getByRole('menuitem', {name: 'Merge with another word'}).click();
  await manager.page.getByTestId('merge-candidate').filter({hasText: 'stays'}).click();
  await manager.page.getByRole('button', {name: 'Merge words'}).click();
  await expect(manager.page.getByText(/^Merged .* into /)).toBeVisible();

  editor.network.restore();
  await expect(editor.page.getByTestId('merged-entry-alert')).toContainText('This word was merged into');
  await expect.poll(async () => glosses(await manager.getEntry(stays.id))).toEqual(['goes, edited offline', 'stays']);
  await expectSameEntry(stays.id, manager, editor);

  await syncWithFieldWorks(manager.page, manager.lexbox, projectCode);
  const fieldWorks = await FieldWorksRepo.cloneToTemp(lexboxServer, projectCode, testUser, testPassword);
  expect(await fieldWorks.hasEntry(goes.id)).toBe(false);
  expect(await fieldWorks.getEntry(stays.id)).toContain('>goes, edited offline<');

  await fieldWorks.changeEntry(stays.id, entry => entry.replace('>goes, edited offline<', '>goes, edited in FieldWorks<'));
  await syncWithFieldWorks(manager.page, manager.lexbox, projectCode);
  for (const device of [manager, editor]) {
    await expect.poll(async () => glosses(await device.getEntry(stays.id))).toEqual(['goes, edited in FieldWorks', 'stays']);
  }

  await editor.openEntry(stays.id);
  editor.network.cut();
  await editGloss(editor, stays.id, 'stays, edited offline');
  await manager.page.getByRole('link', {name: 'Activity'}).or(manager.page.getByRole('button', {name: 'Activity'})).click();
  await manager.page.getByRole('row').filter({hasText: /Merged .* into/}).click();
  await manager.page.getByRole('button', {name: 'Undo merge'}).click();
  await expect(manager.page.getByText('The merge was undone')).toBeVisible();
  editor.network.restore();

  for (const device of [manager, editor]) {
    await expect.poll(async () => glosses(await device.getEntry(goes.id))).toEqual(['goes, edited in FieldWorks']);
    await expect.poll(async () => glosses(await device.getEntry(stays.id))).toEqual(['stays, edited offline']);
  }
  await syncWithFieldWorks(manager.page, manager.lexbox, projectCode);
  await fieldWorks.pull();
  expect(await fieldWorks.getGloss(goes.id, 'en')).toBe('goes, edited in FieldWorks');
  expect(await fieldWorks.getGloss(stays.id, 'en')).toBe('stays, edited offline');
  expect(await fieldWorks.getEntry(stays.id)).not.toContain('goes');

  // Everybody agrees, so there's nothing left to do
  expect(await syncWithFieldWorks(manager.page, manager.lexbox, projectCode)).toEqual({fwdataChanges: 0, crdtChanges: 0, refusedMerges: 0});
  await expectSameEntry(stays.id, manager, editor);
  await expectSameEntry(goes.id, manager, editor);
});
