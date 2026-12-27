import {start, shot, pick, field} from './lib.mjs';
const {browser, open} = await start();
let p = await open('/'); await p.waitForTimeout(6000); await shot(p,'home');
p = await open('/project/farm/browse'); await p.waitForTimeout(6000); await pick(p,'nyumba'); await p.waitForTimeout(1500); await shot(p,'farm');
console.log(await p.locator('[data-field-id]').evaluateAll(e=>e.map(x=>x.dataset.fieldId)));
console.log(p.errs);
const q = await open('/fwdata/farm-classic/browse'); await q.waitForTimeout(6000); await pick(q,'nyumba'); await q.waitForTimeout(1500); await shot(q,'classic'); console.log(q.errs);
await browser.close();
