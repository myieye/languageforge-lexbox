import {expect, test, type Page} from '@playwright/test';
import {assertScreenshotInBothColorSchemes} from '../helpers/argos-screenshot';
import {DemoProjectPage} from './demo-project.page';

const phone = {width: 360, height: 740};

/** What the device remembers when the app starts. Reloading keeps what the app itself stored since. */
async function remember(page: Page, values: Record<string, string>) {
  await page.addInitScript((stored) => {
    if (sessionStorage.getItem('remembered')) return;
    sessionStorage.setItem('remembered', 'true');
    for (const [key, value] of Object.entries(stored)) localStorage.setItem(key, value);
  }, values);
}

/** A device whose last version knew no headline of this one */
async function updated(page: Page, more: Record<string, string> = {}) {
  await remember(page, {WhatsNewSeen: 'something-older', ...more}); // eslint-disable-line @typescript-eslint/naming-convention
}

async function openHome(page: Page) {
  await page.addInitScript(() => {
    const project = {name: 'Test dictionary', code: 'test', id: 'test', crdt: true, fwdata: false, lexbox: false, role: 'Manager'};
    /* eslint-disable @typescript-eslint/naming-convention */
    const services: Record<string, object> = {
      CombinedProjectsService: {
        localProjects: () => Promise.resolve([project]),
        remoteProjects: () => Promise.resolve([]),
        supportsFwData: () => Promise.resolve(false),
      },
      AuthService: {servers: () => Promise.resolve([])},
      ImportFwdataService: {},
      FwLiteConfig: {appVersion: 'test', feedbackUrl: '', os: 'Web'},
      UpdateService: {},
    };
    // the app's own setup keeps a DotNetServiceProvider that is already there
    Object.assign(window, {lexbox: {DotNetServiceProvider: {getService: (key: string) => services[key]}}});
    /* eslint-enable @typescript-eslint/naming-convention */
  });
  // index.html sends '/' to the demo project, and the app sends unknown paths to its home page
  await page.goto('/home');
  await expect(page.getByText('Test dictionary')).toBeVisible();
}

function dialog(page: Page) {
  return page.getByRole('dialog', {name: "What's new"});
}

/** The row in the sidebar. Its name includes the number of headlines, unlike the item in the menu. */
function row(page: Page) {
  return page.getByRole('button', {name: /^What's new \d+ new/});
}

function menuButton(page: Page) {
  return page.getByRole('button', {name: 'Toggle sidebar'});
}

function menuButtonWithDot(page: Page) {
  return page.getByRole('button', {name: "Toggle sidebar, what's new"});
}

/** The headlines under a heading of the list */
function headlines(page: Page, heading: string) {
  return dialog(page).getByRole('heading', {name: heading}).locator('xpath=following-sibling::ul[1]').getByRole('listitem');
}

async function restart(page: Page) {
  await page.reload();
  await new DemoProjectPage(page).waitFor();
}

test('a first start says nothing, and the list is under Help & more', async ({page}) => {
  await new DemoProjectPage(page).goto();
  await expect.poll(() => page.evaluate(() => localStorage.getItem('WhatsNewSeen'))).toContain('tasks');
  await expect(row(page)).toHaveCount(0);

  await page.getByRole('button', {name: 'Help & more'}).click();
  await page.getByRole('button', {name: "What's new"}).click();
  await expect(dialog(page).getByRole('listitem').first()).toBeVisible();
  await expect(dialog(page).getByRole('heading', {name: 'New for you'})).toHaveCount(0);

  await restart(page);
  await expect(row(page)).toHaveCount(0);
});

test('after an update a row waits in the sidebar until it is opened', async ({page}) => {
  await updated(page);
  const project = new DemoProjectPage(page);
  await project.goto();
  await expect(row(page)).toBeVisible();
  await expect(dialog(page)).toHaveCount(0);
  await expect(menuButtonWithDot(page)).toHaveCount(0); // the sidebar is open

  await restart(page);
  await row(page).click();
  await expect(headlines(page, 'New for you').first()).toBeVisible();
  await expect(dialog(page).getByRole('heading', {name: 'Earlier'})).toHaveCount(0);

  await page.keyboard.press('Escape');
  await expect(dialog(page)).toHaveCount(0);
  await expect(row(page)).toHaveCount(0);
  await expect(page.getByRole('button', {name: 'Help & more'})).toBeFocused();

  // looking again in the same session shows the same
  await page.keyboard.press('Enter');
  await page.getByRole('button', {name: "What's new"}).click();
  await expect(headlines(page, 'New for you').first()).toBeVisible();

  await restart(page);
  await expect(row(page)).toHaveCount(0);
});

test('how it draws attention', async ({page}) => {
  await updated(page);
  await new DemoProjectPage(page).goto();
  await expect(row(page)).toBeVisible();
  // the row in the sidebar on a computer, and the dot on a phone
  await assertScreenshotInBothColorSchemes(page, 'whats-new-sidebar');
});

test('how the list looks', async ({page}) => {
  await updated(page);
  await new DemoProjectPage(page).goto();
  await row(page).click();
  await expect(headlines(page, 'New for you').first()).toBeVisible();
  await assertScreenshotInBothColorSchemes(page, 'whats-new-dialog');
});

test('someone who skipped versions sees all that is new to them, above the rest', async ({page}) => {
  // find out which headlines this version has, then forget three of them
  const project = new DemoProjectPage(page);
  await project.goto();
  await expect.poll(() => page.evaluate(() => localStorage.getItem('WhatsNewSeen'))).toBeTruthy();
  const known = await page.evaluate(() => {
    const ids = localStorage.getItem('WhatsNewSeen')!.split(' ');
    localStorage.setItem('WhatsNewSeen', ids.slice(3).join(' '));
    return ids.length;
  });

  await restart(page);
  await expect(row(page)).toContainText('3 new');
  await row(page).click();
  await expect(headlines(page, 'New for you')).toHaveCount(3);
  await expect(headlines(page, 'Earlier')).toHaveCount(Math.min(known, 10) - 3);
});

test('"Show me" opens that part of the dictionary', async ({page}) => {
  await updated(page);
  await new DemoProjectPage(page).goto();
  await row(page).click();
  await dialog(page).getByRole('listitem').filter({hasText: 'one word after another'}).getByRole('button', {name: 'Show me'}).click();
  await expect(dialog(page)).toHaveCount(0);
  await expect(page).toHaveURL(/\/tasks$/);
  await page.goBack();
  await expect(page).toHaveURL(/\/browse/);
  await expect(dialog(page)).toHaveCount(0);
});

test('"Show me" opens the meaning index, if the dictionary has one', async ({page}) => {
  await updated(page);
  await new DemoProjectPage(page).goto();
  await row(page).click();
  const headline = dialog(page).getByRole('listitem').filter({hasText: 'by its meaning, with an index'});
  await expect(headline).toBeVisible();
  await expect(headline.getByRole('button', {name: 'Show me'})).toHaveCount(0);

  await page.evaluate(() => window.__PLAYWRIGHT_UTILS__.demoApi.setReversalIndexes({en: [{id: 'stone', text: 'stone'}]}));
  await headline.getByRole('button', {name: 'Show me'}).click();
  await expect(dialog(page)).toHaveCount(0);
  await expect(page).toHaveURL(/\/reversal$/);
  await expect(page.getByRole('heading', {name: 'Meaning index'})).toBeVisible();
});

test('the home screen shows the newest headline, and has the list in its menu', async ({page}) => {
  await updated(page);
  await openHome(page);
  await expect(row(page)).toBeVisible();
  await row(page).click();
  await expect(headlines(page, 'New for you').first()).toBeVisible();
  await expect(dialog(page).getByRole('button', {name: 'Show me'})).toHaveCount(0); // no dictionary is open
  await page.keyboard.press('Escape');
  await expect(row(page)).toHaveCount(0);

  await page.keyboard.press('Enter'); // the focus went to the menu
  await page.getByRole('menuitem', {name: "What's new"}).click();
  await expect(dialog(page)).toBeVisible();
});

test('the row on the home screen can be hidden', async ({page}) => {
  await updated(page);
  await openHome(page);
  await page.getByRole('button', {name: "Hide what's new"}).click();
  await expect(row(page)).toHaveCount(0);
  await page.goto('/home');
  await expect(page.getByText('Test dictionary')).toBeVisible();
  await expect(row(page)).toHaveCount(0);
});

test('in another language', async ({page}) => {
  // Pretends that this text has its translation, so the test doesn't depend on the current ones
  await page.route('**/locales/sw.po*', async (route) => {
    const response = await route.fetch();
    await route.fulfill({response, body: (await response.text()).replace("What's new", 'Mambo mapya')});
  });
  await updated(page, {locale: 'sw'});
  await page.goto('/testing/project-view');
  await page.getByRole('button', {name: /^Mambo mapya/}).click();
  await expect(page.getByRole('dialog', {name: 'Mambo mapya'}).getByRole('listitem').first()).toBeVisible();
});

test.describe('on a device in another language', () => {
  test.use({locale: 'fr-CA'});

  test('it is announced in the language of the device', async ({page}) => {
    await page.route('**/@id/__x00__virtual:translated-locales*', (route) => route.fulfill({
      contentType: 'text/javascript', body: 'export default {"fr": 1}',
    }));
    await page.route('**/locales/fr.po*', async (route) => {
      const response = await route.fetch();
      await route.fulfill({response, body: (await response.text()).replace("What's new", 'Quoi de neuf')});
    });
    await updated(page);
    await page.goto('/testing/project-view');
    await page.getByRole('button', {name: /^Quoi de neuf/}).click();
    await expect(page.getByRole('dialog', {name: 'Quoi de neuf'}).getByRole('listitem').first()).toBeVisible();
  });
});

test.describe('on a phone', () => {
  test.use({viewport: phone, hasTouch: true});

  test('a dot on the menu button leads to the list', async ({page}) => {
    await updated(page);
    await new DemoProjectPage(page).goto();
    await expect(menuButtonWithDot(page)).toBeVisible();
    await menuButton(page).click();
    await row(page).click();
    await expect(headlines(page, 'New for you').first()).toBeVisible();
    expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBeLessThanOrEqual(phone.width);

    await page.goBack();
    await expect(dialog(page)).toHaveCount(0);
    await expect(row(page)).toHaveCount(0);
    await page.keyboard.press('Escape'); // closes the sidebar
    await expect(menuButton(page)).toBeVisible();
    await expect(menuButtonWithDot(page)).toHaveCount(0);
  });

  test('"Show me" leaves nothing open and Back returns to the words', async ({page}) => {
    await updated(page);
    await new DemoProjectPage(page).goto();
    await menuButton(page).click();
    await row(page).click();
    await dialog(page).getByRole('listitem').filter({hasText: 'one word after another'}).getByRole('button', {name: 'Show me'}).click();
    await expect(page).toHaveURL(/\/tasks$/);
    await expect(page.getByRole('dialog')).toHaveCount(0);
    await page.goBack();
    await expect(page).toHaveURL(/\/browse/);
  });

  test('the home screen fits', async ({page}) => {
    await updated(page);
    await openHome(page);
    await expect(row(page)).toBeVisible();
    expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBeLessThanOrEqual(phone.width);
  });
});
