import {expect, expectSameEntry, test, type Device} from './helpers/device';
import {FieldWorksRepo} from './helpers/fieldworks-repo';
import {addPicture, expectPictures, picture, recording} from './helpers/media';
import {syncWithFieldWorks} from './helpers/project-operations';
import {lexboxServer, projectCode, testPassword, testUser} from './config';

const word = (device: Device) => device.page.locator('[data-field-id="lexemeForm"]').first();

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
    await manager.page.getByRole('dialog').getByRole('button', {name: 'Turn on audio'}).click();
  }
  await expect(addAudio(editor)).toBeVisible();

  const [managersPicture, editorsPicture] = [picture(40), picture(50)];
  await addAudio(manager).click();
  await manager.page.getByRole('dialog').locator('input[type="file"]').setInputFiles({name: 'word.wav', mimeType: 'audio/wav', buffer: recording()});
  await manager.page.getByRole('button', {name: 'Save audio'}).click();
  await expect(manager.page.getByText('Audio saved and uploaded to Lexbox')).toBeVisible();
  await addPicture(manager.page, managersPicture);

  const play = word(editor).getByRole('button', {name: /^Play audio/});
  await play.click();
  await expect(word(editor).getByRole('button', {name: /^Pause audio/})).toBeVisible();
  await expectPictures(editor.page, [40]);

  editor.network.cut();
  await addPicture(editor.page, editorsPicture);
  await expectPictures(editor.page, [40, 50]);
  editor.network.restore();
  await expect.poll(async () => (await manager.getEntry(id))?.senses[0].pictures.length).toBe(2);
  await expectPictures(manager.page, [40, 50]);

  await syncWithFieldWorks(manager.page, manager.lexbox, projectCode);
  const fieldWorks = await FieldWorksRepo.cloneToTemp(lexboxServer, projectCode, testUser, testPassword);
  const files = await fieldWorks.getLinkedFiles();
  const entry = await fieldWorks.getEntry(id);
  const pathOf = (content: Buffer) => [...files].find(([, file]) => file.equals(content))?.[0];
  expect(pathOf(managersPicture)).toMatch(/^Pictures\//);
  expect(pathOf(editorsPicture)).toMatch(/^Pictures\//);
  // Kept as FLAC, which takes less space and loses nothing
  const [audioPath, audio] = [...files].find(([path]) => path.startsWith('AudioVisual/') && entry.includes(`>${path.slice('AudioVisual/'.length)}<`)) ?? [];
  expect(audioPath).toMatch(/word\.flac$/);
  expect(audio?.subarray(0, 4).toString()).toBe('fLaC');

  // Lexbox's own name has no port, unlike the devices' names for it, so this sync changes the addresses of the files. They still work.
  expect((await syncWithFieldWorks(manager.page, manager.lexbox, projectCode)).fwdataChanges).toBe(0);
  expect(await syncWithFieldWorks(manager.page, manager.lexbox, projectCode)).toEqual({fwdataChanges: 0, crdtChanges: 0, refusedMerges: 0});
  await expectSameEntry(id, manager, editor);
  for (const device of [manager, editor]) {
    await device.openEntry(id);
    await expectPictures(device.page, [40, 50]);
  }
});
