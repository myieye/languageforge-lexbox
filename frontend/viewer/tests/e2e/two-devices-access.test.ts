import {expect, test, type Device} from './helpers/device';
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

async function openSyncDialog({page}: Device) {
  await page.getByRole('button', {name: 'Sync Changes'}).click();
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
  await expect(editor.page.getByRole('button', {name: 'Sync Changes'})).toContainText('Offline', {timeout: 60_000});
  await openSyncDialog(editor);
  await expect(syncDialog(editor)).toContainText("1 change on this device hasn't been sent yet.");
  await editor.page.keyboard.press('Escape');

  editor.network.restore();
  await expectWord(manager, offline);
  await expect(editor.page.getByRole('button', {name: 'Sync Changes'})).not.toContainText('Offline');

  // Lexbox renews a login when the role has changed, and refuses that for a locked account
  await lexbox.setLocked('editor', true);
  await lexbox.changeRole('editor', projectCode, 'MANAGER');
  await openSyncDialog(editor);
  await syncDialog(editor).getByRole('button', {name: 'Sync now'}).click();
  await expect(syncDialog(editor)).toContainText('Finished at');
  await editor.page.keyboard.press('Escape');
  await editor.projectPage.addEntry(loggedOut, `gloss of ${loggedOut}`);
  await expect(editor.page.getByRole('button', {name: 'Sync Changes'})).toContainText('Not logged in');
  await openSyncDialog(editor);
  await expect(syncDialog(editor)).toContainText("1 change on this device hasn't been sent yet.");

  await lexbox.setLocked('editor', false);
  await editor.quit();
  await editor.launch();
  await editor.login('editor');
  await editor.openProject();
  await expectWord(manager, loggedOut);
});

for (const {name, takeAway, giveBack, says} of [
  {
    name: 'lowered to viewer',
    takeAway: () => lexbox.changeRole('editor', projectCode, 'OBSERVER'),
    giveBack: () => lexbox.changeRole('editor', projectCode, 'EDITOR'),
    says: 'Sync failed',
  },
  {
    name: 'removed from the project',
    takeAway: () => lexbox.removeMember('editor', projectCode),
    giveBack: () => lexbox.addMember('editor', projectCode, 'EDITOR'),
    says: 'Sync failed',
  },
]) {
  test(`A person ${name} keeps the unsent work, and sends it when allowed again`, async ({manager, editor}) => {
    test.setTimeout(10 * 60_000);
    const word = `unsent${Date.now()}`;
    editor.network.cut();
    await editor.projectPage.addEntry(word, `gloss of ${word}`);
    await editor.quit();
    await takeAway();

    editor.network.restore();
    await editor.launch();
    await editor.login('editor');
    await editor.openProject();
    await expect(editor.page.getByRole('button', {name: 'Sync Changes'})).toContainText(says);
    await openSyncDialog(editor);
    await expect(syncDialog(editor)).toContainText("1 change on this device hasn't been sent yet.");
    await editor.page.keyboard.press('Escape');
    // More work couldn't be sent either
    await expect(editor.page.getByRole('button', {name: /new (entry|word)/i})).toHaveCount(0);
    await expectWord(editor, word);
    await manager.projectPage.entriesList.filterByText(word);
    await expect(newWord(manager, word)).toHaveCount(0);

    await giveBack();
    await openSyncDialog(editor);
    // Lexbox still judges by the old login the first time
    await expect(async () => {
      await syncDialog(editor).getByRole('button', {name: /Sync now|Try again/}).click();
      await expect(syncDialog(editor)).toContainText('Finished at', {timeout: 10_000});
    }).toPass({timeout: 60_000});
    await expect(syncDialog(editor)).not.toContainText("hasn't been sent");
    await editor.page.keyboard.press('Escape');
    await expectWord(manager, word);
    await expect(editor.page.getByRole('button', {name: /new (entry|word)/i}).first()).toBeVisible();
  });
}
