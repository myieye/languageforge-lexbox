import {start,shot,sleep,log,words,find,brief,open,openMenu,btns,fld,put,exchange,cli,png,T} from './lib.mjs'; import fs from 'fs';
const {ctx,page}=await start('B'); const a=await start('A'); const p=a.page; const get1=async (d,id)=>(await words(d)).find(e=>e.id===id);
await p.goto('/project/lab/add-words'); await p.getByRole('button',{name:'Record a word'}).waitFor({timeout:60000}); await sleep(1200);
const W=p.getByLabel(/^Word /), M=p.getByLabel(/^Meaning /); const saved=async()=>{await sleep(400);await p.waitForFunction(()=>document.querySelector('[data-testid=word-card]')?.dataset.status!=='saving',null,{timeout:60000})};
const type=async(w,m)=>{await W.fill(w);await W.press('Enter');await M.fill(m);await M.press('Enter');await saved()};
const merge=async(into,other)=>{const i=(await find('B',into))[0];await open(page,i.id);await openMenu(page,'Merge with...');await page.getByRole('dialog').getByRole('textbox').fill(other);await sleep(1000);await page.getByTestId('merge-candidate').filter({hasText:other}).first().click();await page.getByTestId('merge-preview').waitFor();await sleep(500);await page.getByRole('button',{name:'Merge words'}).click();await sleep(1500);return i.id};
await type('mphasa','mat'); await exchange('A','B'); 
log('mphasa',brief((await find('B','mphasa'))[0]));
const into=await merge('msika','mphasa'); await exchange('B','A'); await sleep(1000);
await shot(p,'d1-aftermerge'); await p.getByTestId('photo-file').setInputFiles({name:'x.png',mimeType:'image/png',buffer:png}); await sleep(3000); await shot(p,'d1-photo');
log('msika',brief(await get1('A',into))); log('n',(await words('A')).length); const last=(await words('A')).filter(e=>!Object.values(e.lexemeForm).length); log('textless',last.map(brief));
// 2: typed word, meaning moved in FieldWorks, then the meaning gets a photo / gloss
await type('mpeni','knife'); await exchange('A'); cli('sync'); fs.writeFileSync(T+'/ops3.txt','movesense|mpeni|knife|dzuwa\n'); cli('fw','all',T+'/ops3.txt'); cli('sync'); await exchange('A','B');
log('mpeni',brief((await find('A','mpeni'))[0])); await sleep(500);
await p.getByTestId('photo-file').setInputFiles({name:'y.png',mimeType:'image/png',buffer:png}); await sleep(4000); await shot(p,'d1-photo2');
log('mpeni',brief((await find('A','mpeni'))[0])); log('dzuwa',brief((await find('A','dzuwa'))[0]));
await ctx.close(); await a.ctx.close();
