import {start,shot,sleep,log,words,find,brief,png,T} from './lib.mjs';
const {ctx,page}=await start('A');
await page.goto('/project/lab/add-words',{timeout:120000}); await page.getByRole('button',{name:'Record a word'}).waitFor({timeout:120000}); await sleep(1500);
await shot(page,'p1-start');
await page.context().setOffline(false);
const n0=(await words('A')).length;
const rec=page.getByRole('button',{name:'Record a word'}), stop=page.getByRole('button',{name:'Stop recording'});
const saved=()=>page.waitForFunction(()=>document.querySelector('[data-testid=word-card]')?.dataset.status!=='saving',null,{timeout:60000});
// topic
log('buttons',await page.getByRole('button').evaluateAll(b=>b.map(x=>x.getAttribute('aria-label')||x.innerText).slice(0,40)));
// 5 by voice only, 3 voice+photo, 4 photo only then text, 8 typed
for(let i=0;i<5;i++){await rec.click();await stop.waitFor();await sleep(1300);await stop.click();await saved();await sleep(300)}
await shot(page,'p1-voice');
log('after voice',(await words('A')).length-n0);
for(let i=0;i<3;i++){await page.getByTestId('photo-file').setInputFiles({name:`img${i}.png`,mimeType:'image/png',buffer:png});await sleep(300);await saved();await rec.click();await stop.waitFor();await sleep(1300);await stop.click();await saved()}
await shot(page,'p1-photo'); log('after photo',(await words('A')).length-n0);
log('buttons',await page.getByRole('button').evaluateAll(b=>b.map(x=>x.getAttribute('aria-label')||x.innerText).slice(0,60)));
await ctx.close();
