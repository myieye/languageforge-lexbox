import {start,shot,open,goMerge,promise,mergeBtn,combine,choose,words,brief,J,sync,steps,field,get} from './lib3.mjs';
const {browser, open:o} = await start(); const p = await o('/project/lab/browse'); p.setDefaultTimeout(9000); await p.waitForTimeout(4000); const step = steps(p);
const w0 = await words('A'); J('nyumba',brief(w0.nyumba)); J('mbuzi',brief(w0.mbuzi));
await step('open and pick', async()=>{ await open(p,'A',w0.nyumba.id); await shot(p,'t1-word'); await goMerge(p,'mbuzi'); await shot(p,'t1-page'); await promise(p); });
await step('combine and choose', async()=>{ await combine(p,'house','goat'); await promise(p); await p.setViewportSize({width:1280,height:2600}); await shot(p,'t1-combined'); await p.setViewportSize({width:390,height:3200}); await p.waitForTimeout(300); await shot(p,'t1-combined-phone'); await p.setViewportSize({width:1280,height:900}); });
J('errs',p.errs); await browser.close();
