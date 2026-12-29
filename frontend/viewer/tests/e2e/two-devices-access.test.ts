import {expect, test, type Device} from './helpers/device';
import {addPicture, expectPictures, picture} from './helpers/media';
import {LexboxAdmin} from './helpers/project-operations';
import {lexboxServer, projectCode, testPassword} from './config';

let lexbox: LexboxAdmin;
test.beforeEach(async () => { lexbox = await LexboxAdmin.login(lexboxServer, testPassword); });
test.afterEach(async () => {
  await lexbox.setLocked('editor', false);
  await lexbox.removeMember('editor', projectCode);
  await lexbox.addMember('editor', projectCode, 'EDITOR');
  await lexbox.dispose();
});

const syncDialog = (device: Device) => device.page.getByRole('dialog');

const syncButton = (device: Device) => device.page.getByRole('button', {name: 'Sync Changes'});

async function openSyncDialog(device: Device) {
  await syncButton(device).click();
}

/** Fails if the sync does. Leaves the dialog open. */
async function syncNow(device: Device) {
  if (!await syncDialog(device).isVisible()) await openSyncDialog(device);
  const button = syncDialog(device).getByRole('button', {name: /^(Sync now|Try again)/});
  const lite = syncDialog(device).getByRole('button', {name: /^Other FieldWorks Lite users/});
  await expect(button.or(lite)).toBeVisible({timeout: 10_000});
  // Viewers can only sync with FieldWorks Lite, so they don't have to choose
  if (await lite.isVisible()) await lite.click();
  await button.click({timeout: 10_000});
  await expect(syncDialog(device)).toContainText('Finished at', {timeout: 15_000});
}

const newWord = (device: Device, word: string) =>
  device.projectPage.entriesList.entryRows.filter({hasText: word}).filter({hasText: `gloss of ${word}`});

/** Nobody presses anything here, a word shows up by itself */
async function expectWord(device: Device, word: string) {
  await device.projectPage.entriesList.filterByText(word);
  await expect(newWord(device, word)).toBeVisible({timeout: 120_000});
}

test('Bad connection and an ended login: nothing typed is lost, and the app says what is wrong', async ({manager, editor}) => {
  test.setTimeout(10 * 60_000);
  const [offline, loggedOut] = [`offline${Date.now()}`, `loggedout${Date.now()}`];

  editor.network.cut();
  await editor.projectPage.addEntry(offline, `gloss of ${offline}`);
  await expect(syncButton(editor)).toContainText('Offline', {timeout: 60_000});
  await openSyncDialog(editor);
  await expect(syncDialog(editor)).toContainText("1 change on this device hasn't been sent yet.");
  await editor.page.keyboard.press('Escape');

  editor.network.restore();
  await expectWord(manager, offline);
  await expect(syncButton(editor)).not.toContainText('Offline');

  // Lexbox renews a login when the role has changed, and refuses that for a locked account
  await lexbox.setLocked('editor', true);
  await lexbox.changeRole('editor', projectCode, 'MANAGER');
  await syncNow(editor);
  await editor.page.keyboard.press('Escape');
  await editor.projectPage.addEntry(loggedOut, `gloss of ${loggedOut}`);
  await expect(syncButton(editor)).toContainText('Not logged in');
  await openSyncDialog(editor);
  await expect(syncDialog(editor)).toContainText("1 change on this device hasn't been sent yet.");

  await lexbox.setLocked('editor', false);
  await editor.quit();
  await editor.launch();
  await editor.login('editor');
  await editor.openProject();
  await expectWord(manager, loggedOut);
});

for (const {name, takeAway, giveBack, canEdit} of [
  {
    name: 'lowered to viewer',
    takeAway: () => lexbox.changeRole('editor', projectCode, 'OBSERVER'),
    giveBack: () => lexbox.changeRole('editor', projectCode, 'EDITOR'),
    canEdit: false,
  },
  {
    name: 'removed from the project',
    takeAway: () => lexbox.removeMember('editor', projectCode),
    giveBack: () => lexbox.addMember('editor', projectCode, 'EDITOR'),
    // Their copy stays theirs, see ARefusal_KeepsTheRole_WhenTheUserIsNoLongerAMember
    canEdit: true,
  },
]) {
  test(`A person ${name} keeps the unsent work, and sends it when allowed again`, async ({manager, editor}) => {
    test.setTimeout(10 * 60_000);
    const word = `unsent${Date.now()}`;
    const [photo, newWordButton] = [picture(30), editor.page.getByRole('button', {name: /new (entry|word)/i})];
    editor.network.cut();
    await editor.projectPage.addEntry(word, `gloss of ${word}`);
    await expect(editor.projectPage.entryView.lexemeFormField.getByRole('textbox').first()).toHaveValue(word);
    await addPicture(editor.page, photo);
    // So that the next login has the new role. Otherwise Lexbox takes changes for up to an hour, until the old one runs out.
    await editor.quit();
    await takeAway();

    editor.network.restore();
    await editor.launch();
    await editor.login('editor');
    await editor.openProject();
    await expect(syncButton(editor)).toContainText('Sync failed');
    await openSyncDialog(editor);
    await expect(syncDialog(editor)).toContainText(/\d changes on this device haven't been sent yet\./);
    await editor.page.keyboard.press('Escape');
    await expect(newWordButton).toHaveCount(canEdit ? 1 : 0);
    await expectWord(editor, word);
    await manager.projectPage.entriesList.filterByText(word);
    await expect(newWord(manager, word)).toHaveCount(0);

    await giveBack();
    // Lexbox still judges by the old login the first time
    await expect(() => syncNow(editor)).toPass({timeout: 60_000});
    await expect(syncDialog(editor)).toContainText('All changes on this device have been sent.');
    await editor.page.keyboard.press('Escape');
    await expect(newWordButton).toHaveCount(1);
    await expectWord(manager, word);
    await newWord(manager, word).click();
    await expectPictures(manager.page, [30]);
  });
}
