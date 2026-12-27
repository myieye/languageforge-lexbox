// A FieldWorks project opened directly
import fs from 'node:fs'; import {execFileSync} from 'node:child_process';
import {start,shot,goMerge,promise,mergeBtn,combine,choose,brief,J,steps,T} from './lib3.mjs';
const F=T+'/worlds/ui/fwcopyB/labfw/labfw.fwdata'; fs.copyFileSync(F,T+'/c0');
const U='http://localhost:5590'; const list=async()=>Object.fromEntries((await (await fetch(U+'/api/mini-lcm/FwData/labfw/entries?count=1000')).json()).map(e=>[Object.values(e.lexemeForm)[0],e]));
const {browser, context} = await start(); const p=await context.newPage(); p.errs=[]; p.on('pageerror',e=>p.errs.push(e.message.slice(0,300))); p.setDefaultTimeout(12000);
const step=steps(p); const w=await list(); J('nyumba',brief(w.nyumba));
await step('merge', async()=>{ await p.goto(`${U}/fwdata/labfw/browse?entryId=${w.nyumba.id}&entryOpen=true`); await p.locator('[data-field-id="lexemeForm"]').first().waitFor({timeout:30000}); await shot(p,'t6-word'); await goMerge(p,'mbuzi'); await combine(p,'house','goat'); await promise(p); await p.setViewportSize({width:1280,height:2200}); await shot(p,'t6-page'); await p.setViewportSize({width:1280,height:900}); await mergeBtn(p).click(); await p.getByText(/^Merged/).waitFor(); await p.waitForTimeout(1500); await shot(p,'t6-merged'); J(' toasts',(await p.locator('[data-sonner-toast]').allInnerTexts())); });
J('after',brief((await list()).nyumba)); await p.waitForTimeout(3000);
await step('old link', async()=>{ await p.goto(`${U}/fwdata/labfw/browse?entryId=${w.mbuzi.id}&entryOpen=true`); await p.waitForTimeout(3000); await shot(p,'t6-old'); J(' says',(await p.getByRole('alert').allInnerTexts()).join('|')); });
J('errs',p.errs); await browser.close();
