import {expect, test, type Locator, type Page} from '@playwright/test';
import {DemoProjectPage} from './demo-project.page';

/** Without scrolling to it first, as `click` would */
const isFree = (button: Locator) => button.evaluate((button) => {
  const {x, y, width, height} = button.getBoundingClientRect();
  return [0.1, 0.9].every(part => button.contains(document.elementFromPoint(x + width / 2, y + height * part)));
});

async function showMessage(page: Page): Promise<Locator> {
  await page.evaluate(() => window.postMessage({type: 'notification', message: 'Something happened'}, '*'));
  const message = page.locator('[data-sonner-toast]').filter({hasText: 'Something happened'});
  await expect(message).toBeVisible();
  await message.evaluate(async (element) => {
    // Before the first frame it has no animation yet
    await new Promise(requestAnimationFrame);
    await Promise.all(element.getAnimations().map(animation => animation.finished));
  });
  await expect(message).toBeInViewport({ratio: 1});
  return message;
}

for (const {screen, viewport, button, floats} of [
  {screen: 'a desktop', viewport: {width: 1280, height: 720}, button: 'Add Meaning', floats: false},
  {screen: 'a phone', viewport: {width: 360, height: 640}, button: 'Meaning', floats: true},
]) {
  test(`a meaning can be added at the end of a word while a message is shown on ${screen}`, async ({page}) => {
    await page.setViewportSize(viewport);
    const projectPage = new DemoProjectPage(page);
    await projectPage.goto();
    await projectPage.entriesList.entryRows.first().click();
    const addMeaning = page.getByRole('button', {name: button, exact: true});
    await expect(addMeaning).toBeVisible();
    await addMeaning.evaluate((element) => {
      const scroller = element.closest('[data-slot="scroll-area-viewport"]')!;
      scroller.scrollTop = scroller.scrollHeight;
    });

    const message = await showMessage(page);
    await expect.poll(() => isFree(addMeaning)).toBe(true);

    // No button that isn't floating moves when the message goes
    const before = await addMeaning.boundingBox();
    await message.getByRole('button', {name: 'Close toast'}).click();
    await expect(message).toHaveCount(0);
    if (!floats) expect(await addMeaning.boundingBox()).toEqual(before);
    await addMeaning.click();
    await expect(page.getByRole('dialog', {name: 'Add Meaning'})).toBeVisible();
  });
}

test('a new word can be added from the list on a phone while a message is shown', async ({page}) => {
  await page.setViewportSize({width: 360, height: 640});
  await new DemoProjectPage(page).goto();
  const newWord = page.getByRole('button', {name: 'New', exact: true});
  await expect.poll(() => isFree(newWord)).toBe(true);
  await showMessage(page);
  await expect.poll(() => isFree(newWord)).toBe(true);
  await newWord.click();
  await expect(page.getByRole('dialog', {name: 'New Word'})).toBeVisible();
});
