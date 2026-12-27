import {start, pick} from './lib.mjs';
const {browser, open} = await start(); const q = await open('/project/audone/browse'); await q.waitForTimeout(3000); await pick(q,'motoz');
console.log(JSON.stringify(await q.getByRole('button').evaluateAll(b=>b.map(x=>x.title||x.getAttribute('aria-label')||x.innerText.slice(0,30)).slice(-40)))); await browser.close();
