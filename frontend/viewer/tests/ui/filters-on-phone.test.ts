import {expect, test} from '@playwright/test';
import {DemoProjectPage} from './demo-project.page';

test.use({viewport: {width: 360, height: 640}, hasTouch: true, isMobile: true});

test('nothing scrolls behind the buttons of the filters, and they speak of words', async ({page}) => {
  await new DemoProjectPage(page).goto();
  await page.getByRole('button', {name: 'Toggle filters'}).tap();
  const drawer = page.getByRole('dialog', {name: 'Filters'});
  const reset = drawer.getByRole('button', {name: 'Reset'});
  await expect(drawer.getByText('Specific field')).toBeAttached();
  await drawer.getByText('Specific field').scrollIntoViewIfNeeded();
  await expect(drawer.getByText('Morph type')).not.toBeInViewport({ratio: 1});

  const {scrolled, contentTop} = await drawer.getByText('Specific field').evaluate(label => {
    let box = label.parentElement!;
    while (!/auto|scroll/.test(getComputedStyle(box).overflowY)) box = box.parentElement!;
    return {scrolled: box.scrollTop, contentTop: box.getBoundingClientRect().top};
  });
  expect(scrolled).toBeGreaterThan(50);
  for (const button of [reset, drawer.locator('button').filter({has: page.locator('.i-mdi-close')}).first()]) {
    const box = (await button.boundingBox())!;
    expect(box.y + box.height).toBeLessThanOrEqual(contentTop + 1);
  }

  await expect(drawer.getByText('Incomplete words')).toBeVisible();
  await expect(drawer.getByText('Any writing system')).toBeVisible();
  await expect(drawer).not.toContainText(/entries|senses/i);
  await drawer.getByRole('button', {name: 'Words missing...'}).tap();
  await page.getByRole('option', {name: 'Meanings'}).tap();
  await expect(drawer.getByText('Missing: Meanings')).toBeVisible();
});
