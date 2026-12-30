import {expect, test, type Page} from '@playwright/test';
import {DemoProjectPage} from './demo-project.page';

function card(page: Page) {
  return page.getByRole('region', {name: 'How should your dictionary look?'});
}
function viewOptions(page: Page) {
  return page.getByRole('button', {name: 'View options'});
}
function stored(page: Page) {
  return page.evaluate(() => localStorage.getItem('StartView'));
}

/** The demo has no host that could tell whether somebody is new, so the question is put on the device here. */
async function openAsNewUser(page: Page): Promise<DemoProjectPage> {
  await page.addInitScript(() => {
    if (!localStorage.getItem('StartView')) localStorage.setItem('StartView', 'ask:3');
  });
  const project = new DemoProjectPage(page);
  await project.goto();
  return project;
}

test.describe('Choosing the view to start with', () => {
  test('isn\'t asked of anybody else', async ({page}) => {
    await new DemoProjectPage(page).goto();
    await expect(viewOptions(page)).toBeVisible();
    await expect(card(page)).toBeHidden();
  });

  test('FieldWorks Classic shows its names at once and stays', async ({page}) => {
    const project = await openAsNewUser(page);
    await expect(card(page).getByRole('button', {name: 'FieldWorks Lite'})).toHaveAttribute('aria-current', 'true');
    await expect(page.getByRole('button', {name: 'New Word'})).toBeVisible();

    await card(page).getByRole('button', {name: 'FieldWorks Classic'}).click();
    await expect(card(page)).toBeHidden();
    await expect(page.getByRole('button', {name: 'New Entry'})).toBeVisible();
    await expect(viewOptions(page)).toBeFocused();
    await expect(page.getByText('You can change this with View options')).toBeVisible();

    await project.goto();
    await expect(page.getByRole('button', {name: 'New Entry'})).toBeVisible();
    await expect(card(page)).toBeHidden();
  });

  test('counts for a project where nothing was chosen', async ({page}) => {
    await page.addInitScript(() => localStorage.setItem('StartView', 'FieldWorks'));
    await new DemoProjectPage(page).goto();
    await expect(page.getByRole('button', {name: 'New Entry'})).toBeVisible();
    await expect(card(page)).toBeHidden();
  });

  test('works with the keyboard, and closing changes nothing', async ({page}) => {
    const project = await openAsNewUser(page);
    await expect(card(page)).toBeVisible();
    await viewOptions(page).focus();
    await page.keyboard.press('Tab');
    await expect(card(page).getByRole('button', {name: 'Close'})).toBeFocused();
    await page.keyboard.press('Enter');
    await expect(card(page)).toBeHidden();
    await expect(viewOptions(page)).toBeFocused();
    await expect(page.getByRole('button', {name: 'New Word'})).toBeVisible();

    await project.goto();
    await expect(viewOptions(page)).toBeVisible();
    await expect(card(page)).toBeHidden();
  });

  test('is over once a view is picked under View options', async ({page}) => {
    await openAsNewUser(page);
    await expect(card(page)).toBeVisible();
    await viewOptions(page).click();
    await page.getByRole('radio', {name: 'FieldWorks Classic'}).click();
    await expect(card(page)).toBeHidden();
    expect(await stored(page)).toBe('FieldWorks');
  });

  test('coming back from a word on a phone isn\'t another opening', async ({page}) => {
    await page.setViewportSize({width: 360, height: 740});
    const project = await openAsNewUser(page);
    await expect(card(page)).toBeVisible();
    await expect.poll(() => stored(page)).toBe('ask:2');

    await project.entriesList.entryRows.first().click();
    await expect(card(page)).toBeHidden();
    await page.goBack();
    await expect(card(page)).toBeVisible();
    expect(await stored(page)).toBe('ask:2');
  });

  test('neither is coming back from another page', async ({page}) => {
    await openAsNewUser(page);
    await expect.poll(() => stored(page)).toBe('ask:2');
    await page.getByRole('button', {name: 'Dashboard'}).click();
    await expect(card(page)).toBeHidden();
    await page.getByRole('button', {name: 'Browse'}).click();
    await expect(card(page)).toBeVisible();
    expect(await stored(page)).toBe('ask:2');
  });

  test('isn\'t asked in a project where a view was chosen before', async ({page}) => {
    await page.addInitScript(() => localStorage.setItem('project:Sena 3:currentView', 'FieldWorks'));
    await openAsNewUser(page);
    await expect(page.getByRole('button', {name: 'New Entry'})).toBeVisible();
    await expect(card(page)).toBeHidden();
    expect(await stored(page)).toBe('ask:3');
  });

  test('leaves words below the screen ready when it comes after the list', async ({page}) => {
    await page.addInitScript(() => {
      localStorage.setItem('StartView', 'ask:3');
      sessionStorage.setItem('demo-default-view-held', 'true');
    });
    await page.goto('/testing/project-view');
    const project = new DemoProjectPage(page);
    await expect(project.entriesList.skeletons.nth(2)).toBeVisible();
    await expect(card(page)).toBeHidden();

    await page.evaluate(() => sessionStorage.removeItem('demo-default-view-held'));
    await expect(card(page)).toBeVisible();
    await project.waitFor();
    const list = (await project.entriesList.table.boundingBox())!;
    expect((await project.entriesList.entryRows.last().boundingBox())!.y).toBeGreaterThan(list.y + list.height);
  });

  test('makes room for the words while somebody searches', async ({page}) => {
    await page.setViewportSize({width: 320, height: 568});
    const project = await openAsNewUser(page);
    await expect(card(page)).toBeVisible();
    // What a small phone has left above its keyboard
    await page.setViewportSize({width: 320, height: 330});
    const search = page.getByRole('textbox', {name: /filter/i});
    await search.fill('nyumba');
    await expect(card(page)).toBeHidden();
    await expect(search).toBeFocused();
    await expect(project.entriesList.entryRows.first()).toBeInViewport({ratio: 0.9});
    await search.fill('');
    await expect(card(page)).toBeVisible();
    expect(await stored(page)).toBe('ask:2');
  });

  test('fits on a narrow phone', async ({page}) => {
    await page.setViewportSize({width: 320, height: 568});
    await openAsNewUser(page);
    await expect(card(page)).toBeVisible();
    const overflow = await card(page).evaluate(el => el.scrollWidth - el.clientWidth);
    expect(overflow).toBeLessThanOrEqual(0);
    expect((await card(page).boundingBox())!.width).toBeLessThanOrEqual(320);
  });
});

test('Isn\'t asked where a manager has chosen, but still in the next project', async ({page}) => {
  await page.addInitScript(() => {
    localStorage.setItem('StartView', 'ask:3');
    sessionStorage.setItem('demo-default-view', 'FieldWorks');
  });
  await new DemoProjectPage(page).goto();
  await expect(page.getByRole('button', {name: 'New Entry'})).toBeVisible();
  await expect(card(page)).toBeHidden();
  expect(await stored(page)).toBe('ask:3');
});
