import {expect, expectSameEntry, test, type Device} from './helpers/device';
import {FieldWorksRepo} from './helpers/fieldworks-repo';
import {syncWithFieldWorks} from './helpers/project-operations';
import {lexboxServer, projectCode, testPassword, testUser} from './config';

// Custom fields that sena-3 has
type Field = 'Plural' | 'Singular' | 'Dialect' | 'Note';
const field = (device: Device, name: Field) => (name === 'Note'
  ? device.page.locator('[data-field-id="note"]')
  : device.page.locator('[data-field-id^="custom-"]').filter({has: device.page.getByText(name, {exact: true})})
).getByRole('textbox').first();

async function type(device: Device, name: Field, text: string) {
  const box = field(device, name);
  if (!await box.isVisible()) {
    await device.page.getByRole('button', {name: 'More fields'}).first().click();
    await device.page.getByRole('menuitem', {name}).click();
  }
  await box.click();
  await box.press('ControlOrMeta+a');
  await box.pressSequentially(text);
  await box.press('Tab');
}

test('Custom fields and history: texts from two devices, a restored one and FieldWorks end up together', async ({manager, editor}) => {
  test.setTimeout(10 * 60_000);
  const {id} = await manager.createEntry({lexemeForm: {seh: `custom${Date.now()}`}, senses: [{gloss: {en: 'custom'}}]} as object);
  await expect.poll(() => editor.getEntry(id)).toBeDefined();
  await manager.openEntry(id);
  await editor.openEntry(id);

  await type(manager, 'Plural', 'first plural');
  await expect(field(editor, 'Plural')).toHaveText('first plural');
  await type(editor, 'Plural', 'second plural');
  await expect(field(manager, 'Plural')).toHaveText('second plural');

  await type(manager, 'Note', 'first note');
  await expect(field(editor, 'Note')).toHaveText('first note');
  await type(editor, 'Note', 'second note');
  await expect(field(manager, 'Note')).toHaveText('second note');

  // One undoes a change in the history while the other, offline, writes in another field
  editor.network.cut();
  await type(editor, 'Singular', 'singular, typed offline');
  await manager.page.locator('header button').filter({has: manager.page.locator('.i-mdi-dots-vertical')}).click();
  await manager.page.getByRole('menuitem', {name: 'History'}).click();
  await manager.page.getByRole('button', {name: 'Undo this change'}).click();
  await expect(manager.page.getByRole('dialog').getByRole('heading', {name: 'Undo this change?'})).toBeVisible();
  await manager.page.getByRole('dialog').getByRole('button', {name: 'Undo this change'}).click();
  await expect(manager.page.getByText('Change undone')).toBeVisible();
  await manager.page.keyboard.press('Escape');
  editor.network.restore();

  await expect.poll(async () => JSON.stringify(await manager.getEntry(id))).toContain('singular, typed offline');
  await expectSameEntry(id, manager, editor);
  for (const device of [manager, editor]) {
    await expect(field(device, 'Note')).toHaveText('first note');
    await expect(field(device, 'Plural')).toHaveText('second plural');
    await expect(field(device, 'Singular')).toHaveText('singular, typed offline');
  }

  await syncWithFieldWorks(manager.page, manager.lexbox, projectCode);
  const fieldWorks = await FieldWorksRepo.cloneToTemp(lexboxServer, projectCode, testUser, testPassword);
  const inFieldWorks = await fieldWorks.getEntry(id);
  for (const text of ['first note', 'second plural', 'singular, typed offline']) expect(inFieldWorks).toContain(`>${text}<`);

  // FieldWorks changes one text while FW Lite changes the other, and gets a field that nobody here knows yet
  await fieldWorks.addCustomField('Dialect');
  await fieldWorks.changeEntry(id, entry => entry
    .replace('>second plural<', '>plural from FieldWorks<')
    .replace('<Custom', '<Custom\n\t\t\tname="Dialect">\n\t\t\t<Str>\n\t\t\t\t<Run\n\t\t\t\t\tws="en">northern</Run>\n\t\t\t</Str>\n\t\t</Custom>\n\t\t<Custom'));
  await type(editor, 'Singular', 'singular, edited again');
  await expect(field(manager, 'Singular')).toHaveText('singular, edited again');
  await syncWithFieldWorks(manager.page, manager.lexbox, projectCode);

  for (const device of [manager, editor]) {
    await expect(field(device, 'Plural')).toHaveText('plural from FieldWorks');
    await expect(field(device, 'Singular')).toHaveText('singular, edited again');
    await expect(field(device, 'Dialect')).toHaveText('northern');
  }
  await fieldWorks.pull();
  const after = await fieldWorks.getEntry(id);
  for (const text of ['plural from FieldWorks', 'singular, edited again', 'northern']) expect(after).toContain(`>${text}<`);

  expect(await syncWithFieldWorks(manager.page, manager.lexbox, projectCode)).toEqual({fwdataChanges: 0, crdtChanges: 0, refusedMerges: 0});
  await expectSameEntry(id, manager, editor);
});
