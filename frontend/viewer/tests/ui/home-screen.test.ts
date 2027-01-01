import {expect, test, type Locator, type Page} from '@playwright/test';
import {fakeProject, loggedIn, loggedOut, openHome, otherServer, type FakeHome} from './home-fakes';

const sena = fakeProject('Sena 3');
const example = fakeProject('Example Dictionary');
const training = fakeProject('Training Project');
const remote = {lexbox: [sena, example, training]};

const lexboxSection = (page: Page) => page.locator('#lexbox');
const placeholders = (page: Page) => page.getByTestId('home-placeholders');
const localRow = (page: Page, name: string) => page.getByRole('link', {name});
const downloadRow = (page: Page, name: string) => lexboxSection(page).getByRole('button', {name});

/** Lets a held call answer */
function release(page: Page, call: string) {
  return page.evaluate((call) => { window.fakeHome.hold = window.fakeHome.hold.filter(c => c !== call); }, call);
}
function change(page: Page, state: Partial<FakeHome>) {
  return page.evaluate((state) => { Object.assign(window.fakeHome, state); }, state);
}
async function top(locator: Locator) {
  return (await locator.boundingBox())!.y;
}

for (const [size, viewport] of Object.entries({desktop: {width: 1100, height: 800}, phone: {width: 390, height: 844}})) {
  test.describe(`home screen on a ${size}`, () => {
    test.use({viewport});

    test('placeholders take exactly the place of the rows that follow', async ({page}) => {
      await openHome(page, {local: [sena], remote, hold: ['servers', 'serverProjects']});
      const local = localRow(page, 'Sena 3');
      await expect(placeholders(page)).toBeVisible();
      const localTop = await top(local);
      const placeholder = (await placeholders(page).boundingBox())!;

      await release(page, 'servers');
      await expect(lexboxSection(page).getByRole('heading', {name: 'Lexbox server'})).toBeVisible();
      expect(await placeholders(page).boundingBox()).toEqual(placeholder);
      await expect(lexboxSection(page).getByRole('status')).toHaveText('Loading projects from Lexbox...');

      await release(page, 'serverProjects');
      await expect(downloadRow(page, 'Training Project')).toBeVisible();
      await expect(placeholders(page)).toHaveCount(0);
      const rows = lexboxSection(page).locator('div:has(> button:has-text("Download"))');
      await expect(rows).toHaveCount(2);
      expect(await top(rows.first())).toBe(placeholder.y);
      const last = (await rows.last().boundingBox())!;
      expect(last.y + last.height).toBeCloseTo(placeholder.y + placeholder.height, 0);
      expect(await top(local)).toBe(localTop);
    });

    test('a server that never answers holds up nothing else and offers another try', async ({page}) => {
      await page.clock.install();
      await openHome(page, {
        local: [sena], remote: {...remote, other: [fakeProject('Late Project', {server: otherServer})]},
        servers: [loggedIn, {...loggedIn, server: otherServer, displayName: 'Other'}],
        hold: ['serverProjects:other'],
      });
      await expect(downloadRow(page, 'Example Dictionary')).toBeVisible();
      await expect(placeholders(page)).toHaveCount(1);

      const other = page.locator('#other');
      await page.clock.fastForward(10_000);
      await expect(other.getByRole('status')).toContainText('Other is taking a long time to answer. You can still use the projects on this device.');
      await expect(placeholders(page)).toHaveCount(0);

      await other.getByRole('button', {name: 'Try again'}).click();
      await expect(placeholders(page)).toBeVisible();
      await release(page, 'serverProjects:other');
      await expect(other.getByRole('button', {name: 'Late Project'})).toBeVisible();
    });

    test('a server that can\'t be reached is not shown as an empty one', async ({page}) => {
      await openHome(page, {local: [sena], remote, unreachable: ['lexbox']});
      await expect(lexboxSection(page).getByRole('status'))
        .toContainText('Can\'t reach Lexbox. Check your internet connection, or try again later. You can still use the projects on this device.');
      await expect(lexboxSection(page).getByText('no projects')).toHaveCount(0);
      await expect(localRow(page, 'Sena 3')).toBeVisible();

      await change(page, {unreachable: []});
      await lexboxSection(page).getByRole('button', {name: 'Try again'}).click();
      await expect(downloadRow(page, 'Example Dictionary')).toBeVisible();
      await expect(lexboxSection(page).getByRole('status')).toBeEmpty();
    });

    test('looks again by itself when the device is back online', async ({page}) => {
      await openHome(page, {remote, unreachable: ['lexbox']});
      await expect(lexboxSection(page).getByRole('status')).toContainText('Can\'t reach Lexbox');
      await change(page, {unreachable: []});
      await page.evaluate(() => window.dispatchEvent(new Event('online')));
      await expect(downloadRow(page, 'Example Dictionary')).toBeVisible();
    });

    test('a refresh keeps the rows until the server turns out to be unreachable', async ({page}) => {
      await openHome(page, {local: [sena], remote});
      const row = downloadRow(page, 'Example Dictionary');
      await expect(row).toBeVisible();
      await change(page, {hold: ['serverProjects'], unreachable: ['lexbox']});
      const refresh = lexboxSection(page).getByRole('button', {name: 'Refresh projects'});
      await refresh.click();
      await expect(refresh).toBeDisabled();
      await expect(row).toBeVisible();
      await expect(placeholders(page)).toHaveCount(0);

      await release(page, 'serverProjects');
      await expect(lexboxSection(page).getByRole('status')).toContainText('Can\'t reach Lexbox');
      // a download would fail
      await expect(row).toHaveCount(0);
    });

    test('a request that breaks after a good one can be tried again, past the cache', async ({page}) => {
      await openHome(page, {remote});
      const row = downloadRow(page, 'Example Dictionary');
      await expect(row).toBeVisible();
      const forced = () => page.evaluate(() => window.fakeHome.calls.filter(c => c === 'forceRefresh:lexbox').length);
      expect(await forced()).toBe(0);

      await change(page, {fail: ['serverProjects']});
      await lexboxSection(page).getByRole('button', {name: 'Refresh projects'}).click();
      await expect(lexboxSection(page).getByRole('status')).toContainText('Can\'t reach Lexbox');
      await expect(row).toHaveCount(0);
      expect(await forced()).toBe(1);

      await change(page, {fail: []});
      await lexboxSection(page).getByRole('button', {name: 'Try again'}).click();
      await expect(row).toBeVisible();
      expect(await forced()).toBe(2);
    });

    test('a project from one server doesn\'t count as downloaded from another', async ({page}) => {
      await openHome(page, {
        local: [sena], remote: {lexbox: [sena], other: [{...sena, server: otherServer}]},
        servers: [loggedIn, {...loggedIn, server: otherServer, displayName: 'Other'}],
      });
      await expect(lexboxSection(page)).toContainText('All your projects from Lexbox that are set up for FieldWorks Lite are on this device.');
      await expect(page.locator('#other').getByRole('button', {name: 'Sena 3'})).toBeVisible();
    });

    test('offers to log in when the login turns out to have expired', async ({page}) => {
      await openHome(page, {remote, unreachable: ['lexbox']});
      await expect(lexboxSection(page).getByRole('status')).toContainText('Can\'t reach Lexbox');
      await change(page, {unreachable: [], servers: [loggedOut]});
      await lexboxSection(page).getByRole('button', {name: 'Try again'}).click();
      await expect(lexboxSection(page).getByRole('button', {name: 'Log in to see projects'})).toBeVisible();
      await expect(lexboxSection(page).getByText('no projects')).toHaveCount(0);
    });

    test('loads the projects of an account that a check for an expired login finds', async ({page}) => {
      const other = {server: otherServer, displayName: 'Other'};
      await openHome(page, {
        remote: {other: [fakeProject('Late Project', {server: otherServer})]},
        servers: [loggedIn, {...other, loggedIn: false}],
      });
      await expect(lexboxSection(page).getByText('no projects')).toBeVisible();
      await expect(page.locator('#other')).toContainText('Log in to download your projects from Other.');
      // e.g. in another window
      await change(page, {servers: [loggedIn, {...loggedIn, ...other}]});
      await lexboxSection(page).getByRole('button', {name: 'Refresh projects'}).click();
      await expect(page.locator('#other').getByRole('button', {name: 'Late Project'})).toBeVisible();
    });

    test('after logging out, the next login starts over', async ({page}) => {
      await openHome(page, {remote});
      await expect(downloadRow(page, 'Sena 3')).toBeVisible();
      await lexboxSection(page).getByRole('button', {name: 'pat@example.com'}).click();
      await page.getByRole('menuitem', {name: 'Log out'}).or(page.getByRole('button', {name: 'Log out'})).click();
      await expect(downloadRow(page, 'Sena 3')).toHaveCount(0);
      await change(page, {hold: ['serverProjects'], remote: {lexbox: [training]}});
      await lexboxSection(page).getByRole('button', {name: 'Log in to see projects'}).click();
      await expect(placeholders(page)).toBeVisible();
      await expect(downloadRow(page, 'Sena 3')).toHaveCount(0);
      await release(page, 'serverProjects');
      await expect(downloadRow(page, 'Training Project')).toBeVisible();
    });

    test('logged out: says what logging in is for, then loads the projects', async ({page}) => {
      await openHome(page, {remote, servers: [loggedOut]});
      await expect(lexboxSection(page)).toContainText('Log in to download your projects from Lexbox.');
      await change(page, {hold: ['serverProjects']});
      await lexboxSection(page).getByRole('button', {name: 'Log in to see projects'}).click();
      // not "no projects": that was the answer for nobody
      await expect(placeholders(page)).toBeVisible();
      await expect(lexboxSection(page).getByText('no projects')).toHaveCount(0);
      await release(page, 'serverProjects');
      await expect(downloadRow(page, 'Sena 3')).toBeVisible();
    });

    test('logged out and offline: says that logging in needs a connection', async ({page, context}) => {
      await openHome(page, {servers: [loggedOut]});
      await expect(lexboxSection(page)).toContainText('Log in to download your projects from Lexbox.');
      await context.setOffline(true);
      await expect(lexboxSection(page)).toContainText('You appear to be offline. Connect to the internet to log in.');
      await expect(lexboxSection(page).getByRole('button', {name: 'Log in to see projects'})).toBeVisible();
    });

    test('tells "everything is here" from "there is nothing"', async ({page}) => {
      await openHome(page, {
        local: [sena], remote: {lexbox: [sena], other: []},
        servers: [loggedIn, {...loggedIn, server: otherServer, displayName: 'Other'}],
      });
      await expect(lexboxSection(page)).toContainText('All your projects from Lexbox that are set up for FieldWorks Lite are on this device.');
      await expect(lexboxSection(page).getByRole('link', {name: 'I don\'t see my project'})).toBeVisible();
      await expect(page.locator('#other')).toContainText('Your account on Other has no projects for FieldWorks Lite yet.');
      await expect(page.locator('#other').getByRole('link', {name: 'Where are my projects?'})).toBeVisible();
    });

    test('download with the keyboard: busy, then in the local list with the focus', async ({page}) => {
      await openHome(page, {local: [sena], remote, hold: ['downloadProject']});
      const row = downloadRow(page, 'Example Dictionary');
      await row.focus();
      const before = await row.boundingBox();
      await page.keyboard.press('Enter');
      await expect(row).toHaveAccessibleName(/Example Dictionary.*Downloading\.\.\./);
      await expect(row).toHaveAttribute('aria-disabled', 'true');
      await expect(row).toBeFocused();
      expect(await row.boundingBox()).toEqual(before);
      await page.keyboard.press('Enter');

      // a second download doesn't end the first one's busy state
      await downloadRow(page, 'Training Project').click();
      await expect(downloadRow(page, 'Training Project')).toHaveAccessibleName(/Downloading/);
      await expect(row).toHaveAccessibleName(/Downloading/);
      await row.focus();
      expect(await page.evaluate(() => window.fakeHome.calls.filter(c => c === 'downloadProject:example-dictionary'))).toHaveLength(1);

      await change(page, {hold: ['downloadProject:training-project']});
      await expect(localRow(page, 'Example Dictionary')).toBeFocused();
      await expect(row).toHaveCount(0);
      await expect(downloadRow(page, 'Training Project')).toHaveAccessibleName(/Downloading/);
    });

    test('a failed download can be started again', async ({page}) => {
      await openHome(page, {remote, fail: ['downloadProject']});
      await downloadRow(page, 'Example Dictionary').click();
      await expect(page.getByText('Failed to download Example Dictionary')).toBeAttached();
      await expect(downloadRow(page, 'Example Dictionary')).toHaveAttribute('aria-disabled', 'false');
      await change(page, {fail: []});
      await downloadRow(page, 'Example Dictionary').press('Enter');
      await expect(localRow(page, 'Example Dictionary')).toBeVisible();
    });

    test('a project being deleted says so and can\'t be opened', async ({page}) => {
      await openHome(page, {local: [sena, training], hold: ['deleteProject']});
      const before = await top(localRow(page, 'Training Project'));
      await localRow(page, 'Sena 3').click({button: 'right'});
      await page.getByRole('menuitem', {name: 'Delete'}).click();
      await page.getByRole('switch').click();
      await page.getByRole('button', {name: 'Delete Project'}).click();
      await expect(page.getByRole('button', {name: /Sena 3.*Deleting\.\.\./})).toBeVisible();
      await expect(localRow(page, 'Sena 3')).toHaveCount(0);
      expect(await top(localRow(page, 'Training Project'))).toBe(before);
      await release(page, 'deleteProject');
      await expect(page.getByText('Sena 3')).toHaveCount(0);
    });

    test('says what is lost when a project is deleted that is only on this device', async ({page}) => {
      await openHome(page, {local: [sena, fakeProject('Own Dictionary', {server: undefined, lexbox: false}),
        fakeProject('Unreadable', {server: undefined, id: undefined, lexbox: false})]});
      await expect(localRow(page, 'Unreadable')).toHaveAccessibleName('Unreadable (unreadable)');
      for (const [name, says] of [['Sena 3', 'Make sure your changes are synced'], ['Own Dictionary', "This project isn't on Lexbox. If this is the only copy, all its words will be lost"],
        ['Unreadable', "FieldWorks Lite doesn't know if this project is on Lexbox"]]) {
        await localRow(page, name).click({button: 'right'});
        await page.getByRole('menuitem', {name: 'Delete'}).click();
        await expect(page.getByRole('alertdialog')).toContainText(says);
        await page.keyboard.press('Escape');
        await expect(page.getByRole('alertdialog')).toHaveCount(0);
      }
    });

    test('a project stays busy while another one is deleted or its deletion is cancelled', async ({page}) => {
      await openHome(page, {local: [sena, training], hold: ['deleteProject']});
      const busyRow = (name: string) => page.getByRole('button', {name: new RegExp(`${name}.*Deleting`)});
      const askToDelete = async (name: string) => {
        await localRow(page, name).click({button: 'right'});
        await page.getByRole('menuitem', {name: 'Delete'}).click();
        // An Escape pressed before the dialog is there leaves it open
        await expect(page.getByRole('alertdialog')).toBeVisible();
      };
      const confirm = async () => {
        await page.getByRole('switch').click();
        await page.getByRole('button', {name: 'Delete Project'}).click();
      };
      await askToDelete('Sena 3');
      await confirm();
      await expect(busyRow('Sena 3')).toBeVisible();

      await askToDelete('Training Project');
      await page.keyboard.press('Escape');
      await expect(page.getByRole('button', {name: 'Delete Project'})).toHaveCount(0);
      await expect(busyRow('Sena 3')).toBeVisible();

      await askToDelete('Training Project');
      await confirm();
      await expect(busyRow('Training Project')).toBeVisible();
      await expect(busyRow('Sena 3')).toBeVisible();
    });

    test('first start: the example project says when it is being created', async ({page}) => {
      await openHome(page, {servers: [loggedOut], hold: ['createDemoProject']});
      await page.getByRole('button', {name: 'Create example project'}).click();
      await expect(page.getByRole('button', {name: /Create example project.*Creating\.\.\./})).toBeVisible();
      await release(page, 'createDemoProject');
      await expect(localRow(page, 'Example-Project')).toBeVisible();
    });

    test('says when the local projects can\'t be read, and tries again', async ({page}) => {
      await openHome(page, {local: [sena], fail: ['localProjects']});
      await expect(page.getByText('The projects on this device couldn\'t be loaded.')).toBeVisible();
      await change(page, {fail: []});
      await page.getByRole('button', {name: 'Try again'}).click();
      await expect(localRow(page, 'Sena 3')).toBeVisible();
    });

    test('each project is one stop with a full name', async ({page}) => {
      const practice = fakeProject('Practice', {server: undefined, lexbox: false});
      const classic = fakeProject('Old Lexicon', {crdt: false, fwdata: true, server: undefined});
      await openHome(page, {local: [sena, practice, classic], remote});
      await expect(localRow(page, 'Sena 3')).toHaveAccessibleName('Sena 3 (sena-3) Syncs with Lexbox');
      await expect(localRow(page, 'Practice')).toHaveAccessibleName('Practice (practice) Only on this device');
      await expect(downloadRow(page, 'Example Dictionary')).toHaveAccessibleName('Example Dictionary (example-dictionary) Download');
      await expect(localRow(page, 'Old Lexicon')).toBeVisible();
      for (const name of ['Local', 'Lexbox server', 'Classic FieldWorks projects']) {
        await expect(page.getByRole('heading', {name, exact: true})).toBeVisible();
      }
      await localRow(page, 'Sena 3').focus();
      await page.keyboard.press('Tab');
      await expect(page.getByRole('button', {name: 'Create example project'})).toBeFocused();
      await page.keyboard.press('Shift+Tab');
      await expect(localRow(page, 'Sena 3')).toBeFocused();
    });
  });
}
