import {expect, expectSameEntry, test, type Device} from './helpers/device';
import {FieldWorksRepo} from './helpers/fieldworks-repo';
import {syncWithFieldWorks} from './helpers/project-operations';
import {lexboxServer, projectCode, testPassword, testUser} from './config';

function glosses(entry?: {senses: {gloss: Record<string, string>}[]}) {
  return entry?.senses.map(s => s.gloss['en']);
}

/** Edits a meaning on the screen, and waits until it's saved on this device */
async function editGloss(device: Device, entryId: string, sense: number, gloss: string) {
  await device.openEntry(entryId);
  await device.projectPage.entryView.editGloss(gloss, sense, 'Eng');
  await expect.poll(async () => glosses(await device.getEntry(entryId))).toContain(gloss);
}

/** Opens the project on each device, which syncs, until all of them have these glosses */
async function syncUntil(devices: Device[], entryId: string, expected: string[]) {
  await expect(async () => {
    for (const device of devices) await device.openProject();
    for (const device of devices) {
      await expect.poll(async () => glosses(await device.getEntry(entryId)), {timeout: 5_000}).toEqual(expected);
    }
  }).toPass({timeout: 120_000});
}

test('Two devices: what both edit offline and what FieldWorks edits meanwhile is kept everywhere', async ({manager, editor}) => {
  test.setTimeout(10 * 60_000);
  const {id} = await manager.createEntry({lexemeForm: {seh: `two-devices-${Date.now()}`}, senses: [{gloss: {en: 'one'}}, {gloss: {en: 'two'}}]} as object);
  await syncUntil([manager, editor], id, ['one', 'two']);

  manager.network.cut();
  editor.network.cut();
  await editGloss(manager, id, 0, 'one, by the manager');
  await editGloss(editor, id, 1, 'two, by the editor');
  manager.network.restore();
  editor.network.restore();
  await syncUntil([manager, editor], id, ['one, by the manager', 'two, by the editor']);
  await expectSameEntry(id, manager, editor);

  await syncWithFieldWorks(manager.page, lexboxServer, projectCode);
  const fieldWorks = await FieldWorksRepo.cloneToTemp(lexboxServer, projectCode, testUser, testPassword);
  const inFieldWorks = await fieldWorks.getEntry(id);
  for (const gloss of ['one, by the manager', 'two, by the editor']) expect(inFieldWorks).toContain(`>${gloss}<`);

  // The editor's change is older than the sync that brings the one of FieldWorks, but arrives after it
  editor.network.cut();
  await editGloss(editor, id, 1, 'two, offline again');
  await fieldWorks.changeEntry(id, entry => entry.replace('>one, by the manager<', '>one, by FieldWorks<'));
  expect(await syncWithFieldWorks(manager.page, lexboxServer, projectCode)).toMatchObject({fwdataChanges: 0, crdtChanges: 1});
  editor.network.restore();
  await syncUntil([editor, manager], id, ['one, by FieldWorks', 'two, offline again']);

  expect(await syncWithFieldWorks(manager.page, lexboxServer, projectCode)).toMatchObject({fwdataChanges: 1, crdtChanges: 0});
  await fieldWorks.pull();
  const after = await fieldWorks.getEntry(id);
  for (const gloss of ['one, by FieldWorks', 'two, offline again']) expect(after).toContain(`>${gloss}<`);

  // Everybody agrees, so there's nothing left to do
  expect(await syncWithFieldWorks(manager.page, lexboxServer, projectCode)).toMatchObject({fwdataChanges: 0, crdtChanges: 0});
  await expectSameEntry(id, manager, editor);
});
