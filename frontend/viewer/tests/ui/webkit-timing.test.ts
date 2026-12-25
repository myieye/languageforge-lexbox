import {expect, test, type Page} from '@playwright/test';

import {DemoProjectPage} from './demo-project.page';

// Measures where WebKit on CI spends its time in the unsaved audio tests. Not meant to be merged.
const silence = Buffer.alloc(8044, 128);
silence.write('RIFF', 0); silence.writeUInt32LE(8036, 4); silence.write('WAVEfmt ', 8); silence.writeUInt32LE(16, 16);
silence.writeUInt16LE(1, 20); silence.writeUInt16LE(1, 22); silence.writeUInt32LE(8000, 24); silence.writeUInt32LE(8000, 28);
silence.writeUInt16LE(1, 32); silence.writeUInt16LE(8, 34); silence.write('data', 36); silence.writeUInt32LE(8000, 40);

/** Frame interval, and how late a timer is: slow frames with a free main thread mean slow painting, not slow code */
const frames = (page: Page) => page.evaluate(async () => {
  let late = 0; let ticks = 0;
  let last = performance.now();
  const timer = setInterval(() => { const now = performance.now(); late += now - last - 10; ticks++; last = now; }, 10);
  const start = performance.now();
  let n = 0;
  while (n < 20 && performance.now() - start < 5000) { await new Promise(requestAnimationFrame); n++; }
  clearInterval(timer);
  return {msPerFrame: Math.round((performance.now() - start) / n), timerLateMs: Math.round(late / Math.max(ticks, 1)), animations: document.getAnimations().map(a => (a as CSSAnimation).animationName ?? a.constructor.name).join()};
});

for (const variant of ['as is', 'no animations', 'word hidden', 'no shadows']) {
  test(`timing, ${variant}`, async ({page}) => {
    test.setTimeout(170_000);
    const log = (what: string, value: unknown) => console.log(`TIMING [${variant}] ${what}: ${JSON.stringify(value)}`);
    const time = async (what: string, run: () => Promise<unknown>) => {
      const start = Date.now(); await run(); log(what, Date.now() - start);
    };
    const css = {'as is': '', 'no animations': '*,*::before,*::after{animation:none!important;transition:none!important}', 'word hidden': '#app,main{visibility:hidden}', 'no shadows': '*{box-shadow:none!important;filter:none!important;backdrop-filter:none!important}'}[variant]!;
    const projectPage = new DemoProjectPage(page);
    await time('load', () => projectPage.goto());
    log('frames in the list', await frames(page));
    await time('open word', async () => {
      await projectPage.entriesList.selectFirstFullyVisibleEntry();
      await projectPage.entryView.waitForEntryLoaded();
    });
    log('frames in the word', await frames(page));
    await time('open audio dialog', () => page.getByRole('button', {name: 'Add audio'}).first().click());
    await expect(page.locator('input[type="file"][accept*="audio"]')).toBeAttached();
    log('frames in the empty dialog', await frames(page));
    const save = page.getByRole('button', {name: 'Save audio'});
    await time('choose file', async () => {
      await page.locator('input[type="file"][accept*="audio"]').setInputFiles({name: 'word.wav', mimeType: 'audio/wav', buffer: silence});
      await expect(save).toBeEnabled();
    });
    await page.addStyleTag({content: css});
    log('frames in the audio editor', await frames(page));
    const question = page.getByRole('alertdialog');
    for (let i = 0; i < 2; i++) {
      await time('click X', () => page.getByRole('dialog').getByRole('button', {name: 'Close'}).click());
      await time('question visible', () => expect(question).toBeVisible());
      if (i === 0) log('frames in the question', await frames(page));
      await time(`click Don't discard`, () => question.getByRole('button', {name: `Don't discard`}).click());
      await time('question hidden', () => expect(question).toBeHidden({timeout: 20_000}));
    }
    await time('press X from the page', () => page.evaluate(async () => {
      const start = performance.now();
      [...document.querySelectorAll<HTMLElement>('[role=dialog] button')].find(b => b.getAttribute('aria-label') === 'Close' || b.textContent?.includes('Close'))?.click();
      while (!document.querySelector('[role=alertdialog]') && performance.now() - start < 10_000) await new Promise(r => setTimeout(r, 1));
    }));
  });
}
