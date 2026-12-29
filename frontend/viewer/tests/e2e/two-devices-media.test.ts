import {expect, expectSameEntry, test, type Device} from './helpers/device';
import {FieldWorksRepo} from './helpers/fieldworks-repo';
import {picture, recording} from './helpers/media';
import {syncWithFieldWorks} from './helpers/project-operations';
import {lexboxServer, projectCode, testPassword, testUser} from './config';

const word = (device: Device) => device.page.locator('[data-field-id="lexemeForm"]').first();
const pictures = (device: Device) => device.page.locator('[data-field-id="pictures"]').first();
const pictureWidths = (device: Device) => pictures(device).locator('img').evaluateAll(images => images.map(i => (i as HTMLImageElement).naturalWidth));

test('A recording and pictures added on either device work on the other one and are in FieldWorks', async ({manager, editor}) => {
  test.setTimeout(10 * 60_000);
  const {id} = await manager.createEntry({lexemeForm: {seh: `media${Date.now()}`}, senses: [{gloss: {en: 'media'}}]} as object);
  await expect.poll(() => editor.getEntry(id)).toBeDefined();
  await manager.openEntry(id);
  await editor.openEntry(id);

  // sena-3 has no audio yet. After a retry it has.
  const turnOnAudio = word(manager).getByRole('button', {name: 'Turn on audio', exact: true});
  const addAudio = (device: Device) => word(device).getByRole('button', {name: /^Add audio/});
  await expect(turnOnAudio.or(addAudio(manager))).toBeVisible();
  if (await turnOnAudio.isVisible()) {
    await turnOnAudio.click();
    const dialog = manager.page.getByRole('dialog');
    await dialog.getByRole('radio', {name: 'Sena', exact: true}).click();
    await dialog.getByRole('button', {name: 'Turn on audio'}).click();
  }
  await expect(addAudio(editor)).toBeVisible();

  const [sound, managersPicture, editorsPicture] = [recording(), picture(40), picture(50)];
  await addAudio(manager).click();
  await manager.page.getByRole('dialog').locator('input[type="file"]').setInputFiles({name: 'word.wav', mimeType: 'audio/wav', buffer: sound});
  await manager.page.getByRole('button', {name: 'Save audio'}).click();
  await expect(manager.page.getByText('Audio saved and uploaded to Lexbox')).toBeVisible();
  await addPicture(manager, managersPicture);

  const play = word(editor).getByRole('button', {name: /^Play audio/});
  await play.click();
  await expect(word(editor).getByRole('button', {name: /^Pause audio/})).toBeVisible();
  await expect.poll(async () => {
    const load = pictures(editor).getByRole('button', {name: 'Load picture'});
    if (await load.isVisible()) await load.click();
    return pictureWidths(editor);
  }).toEqual([40]);

  editor.network.cut();
  await addPicture(editor, editorsPicture);
  await expect.poll(() => pictureWidths(editor)).toEqual([40, 50]);
  editor.network.restore();
  await expect.poll(async () => (await manager.getEntry(id))?.senses[0].pictures.length).toBe(2);
  await expect.poll(async () => {
    const load = pictures(manager).getByRole('button', {name: 'Load picture'});
    if (await load.isVisible()) await load.click();
    return pictureWidths(manager);
  }).toEqual([40, 50]);

  await syncWithFieldWorks(manager.page, manager.lexbox, projectCode);
  const fieldWorks = await FieldWorksRepo.cloneToTemp(lexboxServer, projectCode, testUser, testPassword);
  const files = await fieldWorks.getLinkedFiles();
  const entry = await fieldWorks.getEntry(id);
  const pathOf = (content: Buffer) => [...files].find(([, file]) => file.equals(content))?.[0];
  expect(pathOf(managersPicture)).toMatch(/^Pictures\//);
  expect(pathOf(editorsPicture)).toMatch(/^Pictures\//);
  const audioPath = pathOf(sound);
  expect(audioPath).toMatch(/^AudioVisual\//);
  // FieldWorks finds a recording by its file name, kept as the text
  expect(entry).toContain(`>${audioPath!.split('/')[1]}<`);

  expect(await syncWithFieldWorks(manager.page, manager.lexbox, projectCode)).toEqual({fwdataChanges: 0, crdtChanges: 0});
  await expectSameEntry(id, manager, editor);
});

async function addPicture(device: Device, content: Buffer) {
  await pictures(device).locator('input[type="file"]').setInputFiles({name: 'photo.png', mimeType: 'image/png', buffer: content});
  const dialog = device.page.getByRole('dialog');
  await dialog.getByRole('button', {name: 'Submit'}).click();
  await expect(dialog).toHaveCount(0);
}
