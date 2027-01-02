import {start,shot,sleep,log,words,find,brief,open,openMenu,exchange,put,fld,btns,cli,T} from './lib.mjs'; import fs from 'fs';
const ops=(...l)=>{fs.writeFileSync(T+'/ops.txt',l.join('\n'));return cli('fw','all',T+'/ops.txt')};
const by=async(d,id)=>(await words(d)).find(e=>e.id===id); const tree=e=>e&&e.senses.map(s=>`${s.gloss.en}${s.parentSenseId?'<'+(e.senses.find(x=>x.id===s.parentSenseId)?.gloss.en??'?'):''}`).join(', ');

const gi=async(p,g)=>{const l=p.locator('[data-field-id="gloss"] input');for(let i=0;i<await l.count();i++)if(await l.nth(i).inputValue()===g)return l.nth(i);throw new Error('no gloss '+g)};
const st=async(l,...ids)=>{for(const d of ['A','B'])for(const id of ids){const e=await by(d,id);log(l,d,e?e.lexemeForm.seh:'gone',tree(e),brief(e)?.slice(0,900))}};

const revs=async(d,id)=>{const e=await by(d,id);return e};
const rows=async p=>(await p.locator('main').first().innerText()).replace(/\n+/g,' / ').replace(/ \/ \s+/g,' ').slice(0,700);
const conf=async(p,re)=>{const d=p.getByRole('dialog').or(p.getByRole('alertdialog')).last();const r=d.getByRole('button',{name:re}).first();if(await r.count()){await r.click();await sleep(1500);return true}};
await exchange('A','B'); cli('sync'); ops('tip|njira|tip new'); cli('sync'); await exchange('A','B');
const nj=(await find('B','njira'))[0]; await st('start',nj.id);
const b=await start('B'), a=await start('A'); const B=b.page,A=a.page;
// reviewed, comment, then deleted by B; A offline edits the subsense and FW renames another one
await open(A,nj.id); await A.getByTestId('review-bar').getByRole('button',{name:'Mark reviewed'}).click(); await sleep(700); await exchange('A','B');
await open(B,nj.id); await openMenu(B,/Delete/); await sleep(500); await shot(B,'w-del'); await conf(B,/Delete/); await shot(B,'w-del2'); log('B', (await by('B',nj.id))?'still':'gone');
await put(A,await gi(A,'highway'),'highway A'); ops('sub|njira|highway|motorway','glossof|njira|trail|trail FW');
await exchange('B','A','B'); await sleep(1200); await shot(A,'w-A'); cli('sync'); await exchange('A','B'); await st('deleted',nj.id); 
await open(B,nj.id).catch(()=>{}); await sleep(1500); await shot(B,'w-gone'); await btns(B.locator('main').first());
const r=B.getByRole('button',{name:/^Restore/}).first(); if(await r.count()){await r.click(); await sleep(1500); await conf(B,/Restore/);} await shot(B,'w-restored');
await st('restored',nj.id); log('mark',await B.getByTestId('review-bar').innerText().catch(()=>'-'));
await exchange('B','A'); cli('sync'); await exchange('A','B'); cli('sync'); await st('synced',nj.id); await sleep(1500);
log('mark A',await A.getByTestId('review-bar').innerText().catch(()=>'-'),'B',await B.getByTestId('review-bar').innerText().catch(()=>'-'));
ops('tree|njira'); await B.goto('/project/lab/reversal'); await sleep(4000); log('index',await rows(B)); cli('check'); cli('replay','A');
// restore a version of the meaning
await open(B,nj.id); await put(B,await gi(B,'path'),'path X'); await put(B,B.locator('[data-field-id^="custom-379e"] [contenteditable]').first(),'tip X'); await put(B,fld(B,'definition'),'def X');
await B.getByRole('button',{name:'History of Meaning 1',exact:true}).click(); await sleep(1200); const d=B.getByRole('dialog').last(); log((await d.innerText()).replace(/\n+/g,' / ').slice(0,600)); 
const items=d.locator('[role=row],[role=option],li'); log(await items.count()); await d.getByText('path X').first().click().catch(()=>{}); await sleep(500); await d.getByRole('tab',{name:/Later/}).or(d.getByText('Later changes')).first().click().catch(()=>{}); await sleep(900); await shot(B,'w-later'); await btns(d);
const rv=d.getByRole('button',{name:/Restore this version/}).first(); if(await rv.count()){await rv.click(); await sleep(900); await shot(B,'w-ver'); await conf(B,/Restore/);} await shot(B,'w-ver2'); await st('version',nj.id);
await exchange('B','A'); cli('sync'); await exchange('A','B'); cli('sync'); await st('version synced',nj.id); cli('check'); cli('replay','A');
await b.ctx.close(); await a.ctx.close();
