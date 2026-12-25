import {start, shot, pick, field, addPic, editPic, entry, img, J, B, steps} from './lib.mjs';
const [,,code,part]=process.argv; const {browser, open} = await start(); const p = await open(`/project/${code}/browse`); await p.waitForTimeout(4000); p.setDefaultTimeout(7000); const step=steps(p);
const sh=async()=>{for (const w of ['maji','mwana']) J(' '+w,(await entry('Harmony',code,w)).senses[0].pics);};
if (part==='1') await step('same photo on two words', async()=>{ for (const w of ['maji','mwana']) { await pick(p,w); await addPic(p,'second.png','photo of '+w); } await sh(); });
if (part==='2') await step('replace one', async()=>{ await pick(p,'maji'); const d=await editPic(p); await d.locator('input[type=file]').setInputFiles(img('third é.png')); await p.waitForTimeout(1200); await d.getByRole('button',{name:'Submit'}).click(); await d.waitFor({state:'hidden'}); await p.waitForTimeout(700); await sh(); });
if (part==='3') await step('look', async()=>{ await sh(); await pick(p,'mwana'); await field(p,'pictures').scrollIntoViewIfNeeded(); await p.waitForTimeout(1200); await shot(p,'m1-mwana'); });
if (part==='4') { await step('media manager', async()=>{ await p.goto(B+`/project/${code}/media-manager`); await p.waitForTimeout(3500); await shot(p,'mm'); console.log((await p.locator('body').innerText()).slice(0,900)); console.log(await p.locator('button').evaluateAll(b=>b.map(x=>x.ariaLabel||x.title||x.innerText.trim()).filter(Boolean))); }); }
J('errs',p.errs); await browser.close();
