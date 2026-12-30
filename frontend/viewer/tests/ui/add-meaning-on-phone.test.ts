import {expect, test} from '@playwright/test';
import {DemoProjectPage} from './demo-project.page';

test.use({viewport: {width: 360, height: 740}, hasTouch: true, isMobile: true});

test('no button of a word is covered on a phone, and a meaning can be added at the end', async ({page}) => {
  const projectPage = new DemoProjectPage(page);
  await projectPage.goto();
  await page.locator('[role="table"] [role="row"]').first().tap();
  await expect(page.locator('[data-field-id="lexemeForm"]')).toBeVisible();

  // Everything that can be pressed in the lower half, wherever it is while somebody scrolls. At the top, headers stay in sight.
  const covered = await page.evaluate(async () => {
    const viewport = document.querySelector('[data-field-id="lexemeForm"]')!.closest('[data-slot="scroll-area-viewport"]')!;
    const found = new Set<string>();
    let looked = 0;
    for (let top = 0; top <= viewport.scrollHeight; top += 100) {
      viewport.scrollTop = top;
      await new Promise(requestAnimationFrame);
      const area = viewport.getBoundingClientRect();
      for (const button of viewport.querySelectorAll('button, input, [contenteditable=true]')) {
        const {x, y, width, height} = button.getBoundingClientRect();
        const [middleX, middleY] = [x + width / 2, y + height / 2];
        if (!width || middleY < area.top + area.height / 2 || middleY > area.bottom) continue;
        looked++;
        const hit = document.elementFromPoint(middleX, middleY);
        if (hit && !button.contains(hit) && !hit.contains(button)) found.add(button.outerHTML.slice(0, 200));
      }
    }
    return {found: [...found], looked};
  });
  expect(covered.looked).toBeGreaterThan(20);
  expect(covered.found).toEqual([]);

  const add = page.getByRole('button', {name: 'Add meaning'});
  await add.scrollIntoViewIfNeeded();
  const box = (await add.boundingBox())!;
  expect(box.height).toBeGreaterThanOrEqual(44);
  await add.tap();
  await expect(page.getByRole('dialog').getByRole('button', {name: 'Add meaning'})).toBeVisible();
});
