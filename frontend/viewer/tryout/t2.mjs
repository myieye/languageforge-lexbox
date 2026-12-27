import fs from 'node:fs'; import {execFileSync} from 'node:child_process';
import {start,shot,open,goMerge,promise,mergeBtn,combine,choose,words,brief,J,sync,steps,field,get,T} from './lib3.mjs';
const F=T+'/worlds/ui/fw/lab/lab.fwdata'; const diff=(a,b)=>console.log(execFileSync('python3',['/home/user/wt/lab3/backend/FwLite/Tryout/scripts/fwdiff.py',a,b],{encoding:'utf8',maxBuffer:1e8}).slice(0,9000));
const {browser, open:o} = await start(); const p = await o('/project/lab/browse'); p.setDefaultTimeout(9000); await p.waitForTimeout(3000); const step = steps(p);
fs.copyFileSync(F,T+'/f0'); const w0 = await words('A');
await step('comment', async()=>{ await open(p,'A',w0.mbuzi.id); await p.getByRole('button',{name:/comment/i}).first().click(); await p.waitForTimeout(700); await shot(p,'t2-comment'); });
await step('merge with chosen values', async()=>{ await open(p,'A',w0.nyumba.id); await goMerge(p,'mbuzi'); await combine(p,'house','goat'); await choose(p,'Elder','elder 2'); await choose(p,'Usage tips','tip 1'); await choose(p,'Gloss French','goat (fr)'); await choose(p,'Note','note 2'); await promise(p); await mergeBtn(p).click(); await p.getByText(/^Merged/).waitFor(); await shot(p,'t2-merged'); });
J('A',brief((await words('A')).nyumba)); await sync(); fs.copyFileSync(F,T+'/f1'); diff(T+'/f0',T+'/f1'); J('B',brief((await words('B')).nyumba));
await step('undo by toast after the sync', async()=>{ const b=p.getByRole('button',{name:'Undo'}); J(' toast',await b.count()); if(await b.count()) await b.first().click(); else { await p.locator('header button').filter({has: p.locator('.i-mdi-dots-vertical')}).first().click(); await p.getByText('History').click(); await p.waitForTimeout(2500); await shot(p,'t2-history'); await p.getByRole('button',{name:'Undo merge'}).click(); } await p.waitForTimeout(2000); await shot(p,'t2-undone'); });
await sync(); await sync(); fs.copyFileSync(F,T+'/f2'); console.log('=== f0 -> f2'); diff(T+'/f0',T+'/f2'); const w2=await words('A'); for (const n of ['nyumba','mbuzi','nyama','mwana']) { if (JSON.stringify(w0[n])!==JSON.stringify(w2[n])) { J('was '+n,w0[n]); J('is  '+n,w2[n]); } }
J('errs',p.errs); await browser.close();
