import {expect, test, type Page} from '@playwright/test';
import type {IUserNotificationEvent} from '$lib/dotnet-types/generated-types/FwLiteShared/Events/IUserNotificationEvent';
import {FwEventType} from '$lib/dotnet-types/generated-types/FwLiteShared/Events/FwEventType';
import {UserNotificationDuration} from '$lib/dotnet-types/generated-types/FwLiteShared/Events/UserNotificationDuration';
import {UserNotificationType} from '$lib/dotnet-types/generated-types/FwLiteShared/Events/UserNotificationType';
import {DemoProjectPage} from './demo-project.page';

async function showMessage(page: Page, message: string) {
  await page.evaluate(event => window.lexbox.EventBus!.notifyEvent(event), {
    type: FwEventType.UserNotification, isGlobal: true, message,
    notificationType: UserNotificationType.Info, duration: UserNotificationDuration.Infinite,
  } as IUserNotificationEvent);
}

for (const how of ['keyboard', 'mouse']) {
  test(`after a message is closed with the ${how}, the focus is back where it was`, async ({page}) => {
    test.skip(how === 'mouse' && test.info().project.name === 'webkit', 'Safari gives a button no focus when it is clicked');
    const projectPage = new DemoProjectPage(page);
    await projectPage.goto();
    const {headword} = await projectPage.api.getEntryWithEnglishGloss();
    await projectPage.selectEntryByFilter(headword);
    const gloss = page.locator('[data-field-id="gloss"] input').first();
    await gloss.click();
    await page.keyboard.press('End');
    await showMessage(page, 'first message');
    await showMessage(page, 'second message');
    const messages = page.locator('[data-sonner-toast]');
    await expect(messages).toHaveCount(2);

    for (const message of ['second message', 'first message']) {
      const close = messages.filter({hasText: message}).locator('[data-close-button]');
      if (how === 'keyboard') {
        await close.focus();
        await page.keyboard.press('Enter');
      } else {
        await close.click();
      }
      await expect(messages.filter({hasText: message})).toHaveCount(0);
      await expect(gloss).toBeFocused();
    }
    await page.keyboard.type('-typed-on');
    await expect(gloss).toHaveValue(/-typed-on$/);
  });
}

test('a message that comes or goes later takes no focus', async ({page}) => {
  const projectPage = new DemoProjectPage(page);
  await projectPage.goto();
  await projectPage.entriesList.searchInput.click();
  await showMessage(page, 'first message');
  await page.locator('[data-close-button]').focus();
  await page.evaluate(() => (document.activeElement as HTMLElement).blur());
  await showMessage(page, 'second message');
  await expect(page.locator('[data-sonner-toast]')).toHaveCount(2);
  await expect(page.locator('body')).toBeFocused();
});

test('the same message again replaces the one that is still open', async ({page}) => {
  await new DemoProjectPage(page).goto();
  await showMessage(page, 'not saved');
  await showMessage(page, 'another message');
  await showMessage(page, 'not saved');
  await showMessage(page, 'last message');

  const messages = page.locator('[data-sonner-toast]');
  await expect(messages.filter({hasText: 'last message'})).toHaveCount(1);
  await expect(messages).toHaveCount(3);
});
