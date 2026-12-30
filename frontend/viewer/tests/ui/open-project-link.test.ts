import {expect, test, type Page} from '@playwright/test';
import {DemoProjectPage} from './demo-project.page';

const SERVER = {id: 'lexbox.org', authority: 'https://lexbox.org', displayName: 'Lexbox'};
const PROJECT = {
  id: '0f8fad5b-d9cb-469f-a165-70867728950e', name: 'Test words', code: 'test-words', crdt: true, fwdata: false, lexbox: true,
  role: 'EditorLite', server: SERVER,
};

type Found = {state: string, project?: typeof PROJECT, loggedInAs?: string};
const CAN_DOWNLOAD: Found = {state: 'CanDownload', project: PROJECT, loggedInAs: 'Test user'};
const ON_THIS_DEVICE: Found = {state: 'OnThisDevice', project: PROJECT};

type Fake = {found: Found, login: string, pending?: unknown, calls: string[], finishDownload?: () => void, finishLogin?: () => void};
// eslint-disable-next-line @typescript-eslint/naming-convention
type FakeWindow = {fake: Fake, lexbox: {SvelteNavigate: (url: string) => void, ServiceProvider: {setService: (key: string, service: unknown) => void}, EventBus: {notifyEvent: (event: unknown) => void}}};

/** Stands in for the .NET side, which the demo doesn't have */
async function fakeApp(page: Page) {
  await page.evaluate((server) => {
    const w = window as unknown as FakeWindow;
    const fake: Fake = w.fake = {found: {state: 'NotLoggedIn'}, login: 'Success', calls: []};
    const provider = w.lexbox.ServiceProvider;
    provider.setService('OpenProjectService', {
      pendingRequest: () => Promise.resolve(fake.pending),
      findProject: () => { fake.calls.push('find'); return Promise.resolve(fake.found); },
      finishRequest: () => { fake.calls.push('finish'); fake.pending = undefined; return Promise.resolve(); },
    });
    const signIn = (name: string) => () => {
      fake.calls.push(name);
      return new Promise(resolve => fake.finishLogin = () => resolve(fake.login));
    };
    provider.setService('AuthService', {
      servers: () => Promise.resolve([{displayName: server.displayName, loggedIn: false, server}]),
      useSystemWebView: () => Promise.resolve(true),
      signInWebView: signIn('log in'),
      signInWithAnotherAccount: signIn('another account'),
    });
    provider.setService('ImportFwdataService', {});
    provider.setService('CombinedProjectsService', {
      localProjects: () => { fake.calls.push('home'); return Promise.resolve([]); },
      remoteProjects: () => Promise.resolve([]),
      downloadProject: () => { fake.calls.push('download'); return new Promise<void>(resolve => fake.finishDownload = resolve); },
    });
  }, SERVER);
}

async function followLink(page: Page, found: Found, projectId = PROJECT.id) {
  await page.evaluate(({found, projectId, server}) => {
    const w = window as unknown as FakeWindow;
    w.fake.found = found;
    w.fake.pending = {server, projectId, link: `https://lexbox.org/open/${projectId}`};
    w.lexbox.EventBus.notifyEvent({type: 'OpenProjectRequested', isGlobal: true});
  }, {found, projectId, server: SERVER});
}

async function goHome(page: Page) {
  await page.evaluate(() => (window as unknown as FakeWindow).lexbox.SvelteNavigate('/'));
  await expect(page.getByRole('heading', {name: 'Dictionaries'})).toBeVisible();
}

function calls(page: Page) {
  return page.evaluate(() => (window as unknown as FakeWindow).fake.calls);
}

function setFound(page: Page, found: Found) {
  return page.evaluate((found) => { (window as unknown as FakeWindow).fake.found = found; }, found);
}

function finishLogin(page: Page, login: string) {
  return page.evaluate((login) => {
    const {fake} = window as unknown as FakeWindow;
    fake.login = login;
    fake.finishLogin!();
  }, login);
}

test.describe('a link to a project', () => {
  test.beforeEach(async ({page}) => {
    await new DemoProjectPage(page).goto();
    await fakeApp(page);
  });

  test('downloads only when asked to, and then opens only when asked to', async ({page}) => {
    await followLink(page, CAN_DOWNLOAD);
    const dialog = page.getByRole('dialog', {name: 'Download project'});
    await expect(dialog).toContainText(`"Test words" isn't on this device yet.`);
    await expect(dialog).toContainText('Logged in as Test user');
    await page.keyboard.press('Enter'); // someone who is typing must not accept by accident
    await expect(dialog).toBeVisible();
    expect(await calls(page)).toEqual(['find']);

    await dialog.getByRole('button', {name: 'Download'}).click();
    await expect(dialog).toBeHidden();
    await expect(page.getByText('Downloading Test words...')).toBeVisible();
    expect(await calls(page)).toEqual(['find', 'finish', 'download']);

    await followLink(page, {state: 'Downloading', project: PROJECT});
    const again = page.getByRole('dialog', {name: 'Open project'});
    await expect(again).toContainText('"Test words" is already being downloaded.');
    await setFound(page, ON_THIS_DEVICE);
    await page.evaluate(() => (window as unknown as FakeWindow).fake.finishDownload!());
    await expect(page.getByText('Downloaded Test words')).toBeVisible();
    await expect(again).toContainText('"Test words" is on this device.');
    await expect(page).toHaveURL(/\/testing\/project-view/);
    expect((await calls(page)).filter(call => call === 'download')).toHaveLength(1);
  });

  test('changes nothing when it is dismissed', async ({page}) => {
    const url = page.url();
    await followLink(page, CAN_DOWNLOAD);
    await expect(page.getByRole('dialog')).toBeVisible();
    await page.keyboard.press('Escape');
    await expect(page.getByRole('dialog')).toBeHidden();
    expect(await calls(page)).toEqual(['find', 'finish']);
    expect(page.url()).toBe(url);
  });

  test('keeps a new word that is being typed', async ({page}) => {
    await page.getByRole('button', {name: /^New/}).first().click();
    const newEntry = page.getByRole('dialog', {name: /^New (Entry|Word)/});
    const input = newEntry.getByRole('textbox').first();
    await input.fill('half a wo');

    await followLink(page, ON_THIS_DEVICE);
    const dialog = page.getByRole('dialog', {name: 'Open project'});
    await expect(dialog).toContainText('that text is lost');
    await dialog.getByRole('button', {name: 'Keep editing'}).click();
    await expect(dialog).toBeHidden();
    await expect(input).toHaveValue('half a wo');
    await expect(page).toHaveURL(/\/testing\/project-view/);
  });

  test('asks before it leaves another project', async ({page}) => {
    await followLink(page, ON_THIS_DEVICE);
    const dialog = page.getByRole('dialog', {name: 'Open project'});
    await expect(dialog).toContainText('"Test words" is on this device.');
    await expect(page).toHaveURL(/\/testing\/project-view/);
    await dialog.getByRole('button', {name: 'Open project'}).click();
    await expect(page).toHaveURL(/\/project\/test-words/);
  });

  test('opens straight from the home page, where there is nothing to lose', async ({page}) => {
    await goHome(page);
    await followLink(page, ON_THIS_DEVICE);
    await expect(page).toHaveURL(/\/project\/test-words/);
    await expect(page.getByRole('dialog')).toHaveCount(0);
    expect(await calls(page)).toEqual(['home', 'find', 'finish']);
  });

  test('the home page shows the project after the download', async ({page}) => {
    await goHome(page);
    await followLink(page, CAN_DOWNLOAD);
    await page.getByRole('dialog').getByRole('button', {name: 'Download'}).click();
    await page.evaluate(() => (window as unknown as FakeWindow).fake.finishDownload!());
    await expect.poll(() => calls(page)).toEqual(['home', 'find', 'finish', 'download', 'home']);
    await expect(page).toHaveURL(/:\d+\/$/);
  });

  test('logs in first, also after a cancelled login', async ({page}) => {
    await followLink(page, {state: 'NotLoggedIn'});
    const dialog = page.getByRole('dialog');
    await expect(dialog).toContainText('Log in to Lexbox to see this project.');
    expect(await calls(page)).toEqual(['find']);

    await dialog.getByRole('button', {name: 'Log in'}).click();
    await finishLogin(page, 'Cancelled');
    await expect(dialog).toContainText('Login cancelled.');

    await setFound(page, CAN_DOWNLOAD);
    await dialog.getByRole('button', {name: 'Log in'}).click();
    await finishLogin(page, 'Success');
    await expect(dialog).toContainText(`"Test words" isn't on this device yet.`);
    expect(await calls(page)).toEqual(['find', 'log in', 'log in', 'find']);
  });

  test('a link that arrives during the login is shown after it', async ({page}) => {
    await followLink(page, {state: 'NotLoggedIn'});
    const dialog = page.getByRole('dialog');
    await dialog.getByRole('button', {name: 'Log in'}).click();
    await followLink(page, {state: 'NotAvailable', loggedInAs: 'Test user'}, 'e2a0a4ab-3c53-4b5c-8f4b-0d1b9a6a7c11');
    await expect(dialog).toContainText('Log in to Lexbox to see this project.');
    await finishLogin(page, 'Success');
    await expect(dialog).toContainText(`Test user can't open this project on Lexbox.`);
    expect(await calls(page)).toEqual(['find', 'log in', 'find']);
  });

  test('the same link looks again, because they may have joined by now', async ({page}) => {
    await followLink(page, {state: 'NotAvailable', loggedInAs: 'Test user'});
    await expect(page.getByRole('dialog', {name: 'Project not available'})).toBeVisible();
    await followLink(page, CAN_DOWNLOAD);
    await expect(page.getByRole('dialog', {name: 'Download project'})).toBeVisible();
  });

  test('offers another account to someone who is no member', async ({page}) => {
    await followLink(page, {state: 'NotAvailable', loggedInAs: 'Test user'});
    const dialog = page.getByRole('dialog', {name: 'Project not available'});
    await setFound(page, CAN_DOWNLOAD);
    await dialog.getByRole('button', {name: 'Use a different account'}).click();
    await finishLogin(page, 'Success');
    await expect(page.getByRole('dialog', {name: 'Download project'})).toBeVisible();
  });

  test('can try again when there was no network', async ({page}) => {
    await followLink(page, {state: 'Offline'});
    const dialog = page.getByRole('dialog');
    await expect(dialog).toContainText('Connect to the internet to download it.');
    await setFound(page, CAN_DOWNLOAD);
    await dialog.getByRole('button', {name: 'Try again'}).click();
    await expect(page.getByRole('dialog', {name: 'Download project'})).toBeVisible();
  });

  for (const [state, text] of [
    ['NotSetUpForFwLite', '"Test words" is not yet set up for FieldWorks Lite.'],
    ['NotAMember', `You aren't a member of this project.`],
    ['LocalProjectUnreadable', `so don't delete it`],
    ['CodeInUse', `Another project on this device uses the same code, so "Test words" can't be downloaded.`],
  ]) {
    test(`only explains why not: ${state}`, async ({page}) => {
      await followLink(page, {state, project: PROJECT, loggedInAs: 'Test user'});
      const dialog = page.getByRole('dialog');
      await expect(dialog).toContainText(text);
      await expect(dialog.getByRole('button', {name: /Download|Open|Try|Log in/})).toHaveCount(0);
    });
  }
});
