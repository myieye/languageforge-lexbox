import {start,shot,sleep,log,words,find,brief,open,openMenu,exchange,put,fld,btns,cli,T} from './lib.mjs'; import fs from 'fs';
const ops=(...l)=>{fs.writeFileSync(T+'/ops.txt',l.join('\n'));return cli('fw','all',T+'/ops.txt')};
const by=async(d,id)=>(await words(d)).find(e=>e.id===id); const tree=e=>e&&e.senses.map(s=>`${s.gloss.en}${s.parentSenseId?'<'+(e.senses.find(x=>x.id===s.parentSenseId)?.gloss.en??'?'):''}`).join(', ');

const gi=async(p,g)=>{const l=p.locator('[data-field-id="gloss"] input');for(let i=0;i<await l.count();i++)if(await l.nth(i).inputValue()===g)return l.nth(i);throw new Error('no gloss '+g)};
const st=async(l,...ids)=>{for(const d of ['A','B'])for(const id of ids){const e=await by(d,id);log(l,d,e?e.lexemeForm.seh:'gone',tree(e),brief(e)?.slice(0,900))}};

const rows=async p=>(await p.locator('main').first().innerText()).replace(/\n+/g,' / ').slice(0,900);
await exchange('A','B'); cli('sync');
const nj=(await find('B','njira'))[0]; await st('start',nj.id);
const b=await start('B'), a=await start('A'); const B=b.page,A=a.page;
await B.goto('/project/lab/reversal'); await sleep(6000); await shot(B,'v-rev'); log('B index',await rows(B));
await A.goto('/project/lab/reversal'); await sleep(6000); await shot(A,'v-revA'); log('A index',await rows(A));
await A.getByRole('textbox').first().fill('high'); await sleep(1500); log('A search',await rows(A)); await shot(A,'v-revA2');
await A.getByRole('link',{name:/njira/}).last().click(); await sleep(1800); await shot(A,'v-revA3'); log('A opened',A.url(),await A.locator('h2').allInnerTexts());
await B.getByRole('link',{name:/njira/}).first().click(); await sleep(1500); await shot(B,'v-rev2'); log('B opened',B.url());
// edit the gloss there; delete the middle meaning 1.1 (road); is the index right?
const w=await gi(B,'road').catch(()=>null); if(w){await put(B,w,'road B');} await sleep(800); log('B index after gloss',await rows(B));
await B.getByRole('button',{name:'Delete Meaning 1.1',exact:true}).click(); await sleep(500); await B.getByRole('alertdialog').or(B.getByRole('dialog')).last().getByRole('button',{name:/Delete/}).first().click(); await sleep(1500); await shot(B,'v-rev3'); log('B after delete',tree(await by('B',nj.id))); log('B index',await rows(B)); log('toast',await B.locator('[data-sonner-toast]').allInnerTexts());
await exchange('B','A'); cli('sync'); await exchange('A','B'); await sleep(1500); log('synced',tree(await by('A',nj.id)),'index',await rows(B)); 
// restore: from the activity
await B.goto('/project/lab/activity'); await sleep(3000); await shot(B,'v-act'); await B.getByText(/Deleted meaning/i).first().click(); await sleep(1200); await shot(B,'v-act2'); await btns(B.locator('main').first());
const r=B.getByRole('button',{name:/Restore|Bring back/}).first(); if(await r.count()){await r.click(); await sleep(1500); await shot(B,'v-act3'); const r2=B.getByRole('dialog').or(B.getByRole('alertdialog')).last().getByRole('button',{name:/Restore/}).first(); if(await r2.count()) {await r2.click(); await sleep(1200);}}
await st('restored',nj.id); await exchange('B','A'); cli('sync'); await exchange('A','B'); cli('sync'); await st('synced',nj.id); await B.goto('/project/lab/reversal'); await sleep(4000); log('B index',await rows(B)); fs.writeFileSync(T+'/x','');cli('check'); cli('replay','A');
await b.ctx.close(); await a.ctx.close();
