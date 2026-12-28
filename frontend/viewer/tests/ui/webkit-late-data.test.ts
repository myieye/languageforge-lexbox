import {expect, test, type Page} from '@playwright/test';
import {DemoProjectPage} from './demo-project.page';

/* eslint-disable */
// Lab, not for merging: what happens in WebKit on CI when these two tests need a retry.
async function watchPage(page: Page) {
  await page.addInitScript(() => {
    const w = window as any;
    const t0 = performance.now();
    w.log = [];
    w.note = (what: string) => w.log.push(`${Math.round(performance.now() - t0)} ${what}`);
    let frames = 0;
    const frame = () => { frames++; requestAnimationFrame(frame); };
    requestAnimationFrame(frame);
    w.frames = () => frames;
    for (const type of ['pointerdown', 'click', 'popstate', 'blur', 'focus']) window.addEventListener(type, (e: any) => w.note(`${type} ${e.clientX ?? ''} ${e.target?.tagName ?? ''}`), {capture: true});
    const back = history.back.bind(history);
    history.back = () => { w.note('history.back'); back(); };
    const push = history.pushState.bind(history);
    history.pushState = (...args) => { w.note('pushState ' + (args[0]?.key ?? '')); push(...args); };
    let question = false;
    new MutationObserver(() => {
      const now = !!document.querySelector('[role=alertdialog]');
      if (now !== question) w.note(`question ${question = now}`);
    }).observe(document, {subtree: true, childList: true});
  });
}

for (const block of [0, 1500, 3000]) test(`click outside, page busy for ${block} ms`, async ({page}, info) => {
  await watchPage(page);
  const projectPage = new DemoProjectPage(page);
  await projectPage.goto();
  await projectPage.entriesList.selectFirstFullyVisibleEntry();
  await projectPage.entryView.waitForEntryLoaded();
  await page.getByRole('button', {name: 'Add audio'}).first().click();
  const save = page.getByRole('button', {name: 'Save audio'});
  const silence = Buffer.alloc(8044);
  silence.write('RIFF', 0); silence.writeUInt32LE(8036, 4); silence.write('WAVEfmt ', 8); silence.writeUInt32LE(16, 16);
  silence.writeUInt16LE(1, 20); silence.writeUInt16LE(1, 22); silence.writeUInt32LE(8000, 24); silence.writeUInt32LE(8000, 28);
  silence.writeUInt16LE(1, 32); silence.writeUInt16LE(8, 34); silence.write('data', 36); silence.writeUInt32LE(8000, 40); silence.fill(128, 44);
  await page.locator('input[type="file"][accept*="audio"]').setInputFiles({name: 'word.wav', mimeType: 'audio/wav', buffer: silence});
  await expect(save).toBeVisible();
  await page.evaluate((block) => {
    const w = window as any;
    w.note('click now');
    const back = history.back.bind(history);
    history.back = () => { back(); if (block) setTimeout(() => { const until = performance.now() + block; while (performance.now() < until); w.note('was busy'); }); };
  }, block);
  await page.mouse.click(5, 5);
  const question = page.getByRole('alertdialog', {name: 'Discard this audio?'});
  const shown = await question.waitFor({state: 'visible', timeout: 6000}).then(() => true, () => false);
  await page.waitForTimeout(2500);
  const stays = await question.isVisible();
  console.log(`AUDIO busy ${block} #${info.repeatEachIndex} shown ${shown}, still there ${stays}` + (!shown || !stays || info.repeatEachIndex < 1 ? ' ' + JSON.stringify(await page.evaluate(() => (window as any).log.slice(-14))) : ''));
});
