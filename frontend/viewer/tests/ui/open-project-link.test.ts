import {expect, test, type Page} from '@playwright/test';
import {DemoProjectPage} from './demo-project.page';
import {enablePlugins, openNewPluginStudio} from './plugins/plugin-helpers';

const SERVER = {id: 'lexbox.org', authority: 'https://lexbox.org', displayName: 'Lexbox'};
const PROJECT = {
  id: '0f8fad5b-d9cb-469f-a165-70867728950e', name: 'Test words', code: 'test-words', crdt: true, fwdata: false, lexbox: true,
  role: 'EditorLite', server: SERVER,
};

const OTHER_ID = 'e2a0a4ab-3c53-4b5c-8f4b-0d1b9a6a7c11';

type Found = {state: string, project?: typeof PROJECT, loggedInAs?: string};
const CAN_DOWNLOAD: Found = {state: 'CanDownload', project: PROJECT, loggedInAs: 'Test user'};
const ON_THIS_DEVICE: Found = {state: 'OnThisDevice', project: PROJECT};

type Pending = {link: string, server: typeof SERVER, projectId: string};
type Fake = {found: Found, login: string, pending?: Pending, calls: string[], answerSlowly?: boolean, answers: (() => void)[], finishDownload?: () => void, finishLogin?: () => void};
// eslint-disable-next-line @typescript-eslint/naming-convention
type FakeWindow = {fake: Fake, lexbox: {SvelteNavigate: (url: string) => void, ServiceProvider: {setService: (key: string, service: unknown) => void}, EventBus: {notifyEvent: (event: unknown) => void}}};

/** Stands in for the .NET side, which the demo doesn't have */
async function fakeApp(page: Page) {
  await page.evaluate((server) => {
    const w = window as unknown as FakeWindow;
    const fake: Fake = w.fake = {found: {state: 'NotLoggedIn'}, login: 'Success', calls: [], answers: []};
    const provider = w.lexbox.ServiceProvider;
    provider.setService('OpenProjectService', {
      pendingRequest: () => Promise.resolve(fake.pending),
      findProject: () => {
        fake.calls.push('find');
        const {found} = fake;
        return fake.answerSlowly ? new Promise(resolve => fake.answers.push(() => resolve(found))) : Promise.resolve(found);
      },
      finishRequest: (request: Pending) => {
        fake.calls.push('finish');
        if (fake.pending?.link === request.link) fake.pending = undefined;
        return Promise.resolve();
      },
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
      searchLanguages: () => Promise.resolve([]),
      knownLexboxAccount: () => Promise.resolve(undefined),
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
    const newEntry = page.getByRole('dialog', {name: /^New (entry|word)/});
    const input = newEntry.getByRole('textbox').first();
    await input.fill('half a wo');

    await followLink(page, ON_THIS_DEVICE);
    const dialog = page.getByRole('dialog', {name: 'Open project'});
    await expect(dialog).toContainText('that text may be lost');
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
    await followLink(page, {state: 'NotAvailable', loggedInAs: 'Test user'}, OTHER_ID);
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
    await expect(dialog).toContainText('To download it, check your internet connection, then try again.');
    await setFound(page, CAN_DOWNLOAD);
    await dialog.getByRole('button', {name: 'Try again'}).click();
    await expect(page.getByRole('dialog', {name: 'Download project'})).toBeVisible();
  });

  for (const [state, text] of [
    ['NotSetUpForFwLite', '"Test words" is not yet set up for FieldWorks Lite. Ask a project manager to set it up on Lexbox.'],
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

  test('a link that arrives during the login is shown when the login is given up', async ({page}) => {
    await followLink(page, {state: 'NotLoggedIn'});
    const dialog = page.getByRole('dialog');
    await dialog.getByRole('button', {name: 'Log in'}).click();
    await followLink(page, CAN_DOWNLOAD, OTHER_ID);
    await expect(dialog).toContainText('Log in to Lexbox to see this project.');
    await dialog.getByRole('button', {name: 'Cancel'}).click();
    await expect(dialog).toContainText(`"Test words" isn't on this device yet.`);
  });

  test('a slow answer to an older link is ignored', async ({page}) => {
    await page.evaluate(() => { (window as unknown as FakeWindow).fake.answerSlowly = true; });
    await followLink(page, {state: 'NotAvailable', loggedInAs: 'Test user'});
    await expect.poll(() => calls(page)).toEqual(['find']); // else only the newer link is ever looked for
    await followLink(page, CAN_DOWNLOAD, OTHER_ID);
    await expect.poll(() => calls(page)).toEqual(['find', 'find']);
    await page.evaluate(() => (window as unknown as FakeWindow).fake.answers[1]());
    await expect(page.getByRole('dialog', {name: 'Download project'})).toBeVisible();
    await page.evaluate(() => (window as unknown as FakeWindow).fake.answers[0]());
    await page.waitForTimeout(200); // nothing should happen
    await expect(page.getByRole('dialog', {name: 'Download project'})).toBeVisible();
  });

  test('asks on the home page too when a dialog is open there', async ({page}) => {
    await goHome(page);
    await page.evaluate(() => (window as unknown as {enableDevMode: () => void}).enableDevMode());
    await page.getByRole('button', {name: /New dictionary/}).click();
    const input = page.locator('#new-dictionary-name');
    await input.fill('My new dict');
    await followLink(page, ON_THIS_DEVICE);
    const dialog = page.getByRole('dialog', {name: 'Open project'});
    await expect(dialog).toContainText('that text may be lost');
    await dialog.getByRole('button', {name: 'Keep editing'}).click();
    await expect(input).toHaveValue('My new dict');
    await expect(page).toHaveURL(/:\d+\/$/);
  });

  test('a project whose code starts the same is another project', async ({page}) => {
    await goHome(page);
    await followLink(page, {state: 'OnThisDevice', project: {...PROJECT, code: 'test-words-2'}}, OTHER_ID);
    await expect(page).toHaveURL(/\/project\/test-words-2/);
    await followLink(page, ON_THIS_DEVICE);
    await page.getByRole('dialog').getByRole('button', {name: 'Open project'}).click();
    await expect(page).toHaveURL(/\/project\/test-words$/);
  });
});

test('knows about unsaved work in the plugin studio', async ({page}) => {
  await enablePlugins(page);
  await openNewPluginStudio(page);
  await fakeApp(page);
  await followLink(page, ON_THIS_DEVICE);
  const dialog = page.getByRole('dialog', {name: 'Open project'});
  await expect(dialog).toContainText('"Test words" is on this device.');
  await dialog.getByRole('button', {name: 'Cancel'}).click();

  await page.getByLabel(/Paste (the AI's reply|HTML|a new version)/).fill('<!DOCTYPE html><html><head><title>Mine</title></head><body></body></html>');
  await page.getByRole('button', {name: 'Use this version'}).click();
  await followLink(page, ON_THIS_DEVICE);
  await expect(dialog).toContainText('that text may be lost');
});

test.describe('a link that started the app', () => {
  async function start(page: Page, found: Found) {
    await page.addInitScript(({found, pending}) => {
      const w = window as unknown as {startCalls: string[], lexbox: unknown};
      w.startCalls = [];
      const service = {
        pendingRequest: () => Promise.resolve(pending),
        findProject: () => { w.startCalls.push('find'); return Promise.resolve(found); },
        finishRequest: () => { w.startCalls.push('finish'); return Promise.resolve(); },
      };
      // eslint-disable-next-line @typescript-eslint/naming-convention
      w.lexbox = {DotNetServiceProvider: {getService: (key: string) => key === 'OpenProjectService' ? service : undefined}};
    }, {found, pending: {server: SERVER, projectId: PROJECT.id, link: `https://lexbox.org/open/${PROJECT.id}`}});
    await page.goto('/testing/project-view');
  }

  function startCalls(page: Page) {
    return page.evaluate(() => (window as unknown as {startCalls: string[]}).startCalls);
  }

  test('still asks before it downloads', async ({page}) => {
    await start(page, CAN_DOWNLOAD);
    await expect(page.getByRole('dialog', {name: 'Download project'})).toBeVisible();
    expect(await startCalls(page)).toEqual(['find']);
  });

  test('opens a project on this device instead of the last page', async ({page}) => {
    await start(page, ON_THIS_DEVICE);
    await expect(page).toHaveURL(/\/project\/test-words/);
    await expect(page.getByRole('dialog')).toHaveCount(0);
    expect(await startCalls(page)).toEqual(['find', 'finish']);
  });
});

// Links mostly arrive on a phone, where the dialog is a drawer with a Back handler of its own.
test.describe('on a phone', () => {
  test.use({viewport: {width: 390, height: 800}});

  test.beforeEach(async ({page}) => {
    await new DemoProjectPage(page).goto();
    await fakeApp(page);
  });

  test('opens the project, and Back leaves it', async ({page}) => {
    await followLink(page, ON_THIS_DEVICE);
    await page.getByRole('dialog').getByRole('button', {name: 'Open project'}).click();
    await expect(page).toHaveURL(/\/project\/test-words/);
    await page.waitForTimeout(500); // a Back of the drawer would come late
    await expect(page).toHaveURL(/\/project\/test-words/);
    await expect(page.getByRole('dialog')).toHaveCount(0);
    await page.goBack();
    await expect(page).toHaveURL(/\/testing\/project-view/);
  });

  test('Back dismisses the question', async ({page}) => {
    await followLink(page, CAN_DOWNLOAD);
    await expect(page.getByRole('dialog', {name: 'Download project'})).toBeVisible();
    await expect.poll(() => page.evaluate(() => !!(history.state as {backHandler?: boolean} | null)?.backHandler)).toBe(true);
    await page.goBack();
    await expect(page.getByRole('dialog')).toBeHidden();
    await expect(page).toHaveURL(/\/testing\/project-view/);
    expect(await calls(page)).toEqual(['find', 'finish']);
  });

  test('keeps a new word that is being typed', async ({page}) => {
    await page.getByRole('button', {name: /^New/}).first().click();
    const input = page.getByRole('dialog').getByRole('textbox').first();
    await input.fill('half a wo');
    await followLink(page, ON_THIS_DEVICE);
    const dialog = page.getByRole('dialog', {name: 'Open project'});
    await expect(dialog).toContainText('that text may be lost');
    await dialog.getByRole('button', {name: 'Keep editing'}).click();
    await expect(dialog).toBeHidden();
    await expect(input).toHaveValue('half a wo');
  });
});
