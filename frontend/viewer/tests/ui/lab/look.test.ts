import {test} from '@playwright/test';
import {DemoProjectPage} from '../demo-project.page';
import {alphabets, useWords} from './alphabets';
const out = process.env.OUT ?? '/tmp/run/letters-shots';
const cases: [string, string, string, number, number][] = [
  ['bar', 'fab', 'latin27', 360, 640], ['bar', 'fab', 'thai', 360, 640], ['wide', 'fab', 'latin27', 360, 640], ['wide', 'fab', 'thai', 360, 640], ['wide', 'fab', 'ethiopic', 360, 640],
  ['grid', 'fab', 'latin27', 360, 640], ['grid', 'fab', 'latin43', 360, 640], ['grid', 'fab', 'thai', 360, 640], ['grid', 'fab', 'arabic', 360, 640], ['grid', 'fab', 'ethiopic', 360, 640], ['grid', 'fab', 'chinese', 360, 640],
  ['steps', 'fab', 'ethiopic', 360, 640], ['steps', 'fab', 'chinese', 360, 640],
  ['mix', 'fab', 'latin27', 400, 820], ['mix', 'fab', 'latin27', 360, 640],
  ['grid', 'row', 'thai', 360, 640], ['grid', 'edge', 'thai', 360, 640],
  ['grid', 'fab', 'thai', 1280, 800], ['grid', 'row', 'latin27', 1280, 800], ['bar', 'fab', 'latin27', 1280, 800],
];
for (const [finder, place, alphabet, width, height] of cases) test(`${finder} ${place} ${alphabet} ${width}`, async ({page}) => {
  await page.setViewportSize({width, height});
  await page.addInitScript(([f, p]) => { localStorage.setItem('finder', f); localStorage.setItem('place', p); }, [finder, place]);
  const demo = new DemoProjectPage(page);
  await demo.goto();
  await page.evaluate(useWords, {letters: alphabets[alphabet], perLetter: alphabet === 'chinese' ? 1 : 12});
  await page.waitForTimeout(1200);
  const name = `${out}/${finder}-${place}-${alphabet}-${width}x${height}`;
  await page.screenshot({path: name + '.png'});
  const button = page.locator('[data-finder]');
  if (await button.count()) {
    await button.click();
    await page.waitForTimeout(900);
    await page.screenshot({path: name + '-open.png'});
    if (finder === 'steps') { await page.locator('[data-grid] button').nth(5).click(); await page.waitForTimeout(300); await page.screenshot({path: name + '-open2.png'}); }
  } else if (await page.getByRole('toolbar', {name: 'Jump to letter'}).count()) {
    const box = (await page.getByRole('toolbar', {name: 'Jump to letter'}).boundingBox())!;
    await page.mouse.move(box.x + 12, box.y + box.height * 0.45); await page.mouse.down(); await page.mouse.move(box.x + 12, box.y + box.height * 0.5);
    await page.waitForTimeout(400);
    await page.screenshot({path: name + '-touch.png'});
  }
});
