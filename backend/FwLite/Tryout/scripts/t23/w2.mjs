import {start,shot,sleep,log,words,find,brief,open,openMenu,exchange,put,fld,btns,cli,T} from './lib.mjs'; import fs from 'fs';
const ops=(...l)=>{fs.writeFileSync(T+'/ops.txt',l.join('\n'));return cli('fw','all',T+'/ops.txt')};
const by=async(d,id)=>(await words(d)).find(e=>e.id===id); const tree=e=>e&&e.senses.map(s=>`${s.gloss.en}${s.parentSenseId?'<'+(e.senses.find(x=>x.id===s.parentSenseId)?.gloss.en??'?'):''}`).join(', ');

const gi=async(p,g)=>{const l=p.locator('[data-field-id="gloss"] input');for(let i=0;i<await l.count();i++)if(await l.nth(i).inputValue()===g)return l.nth(i);throw new Error('no gloss '+g)};
const st=async(l,...ids)=>{for(const d of ['A','B'])for(const id of ids){const e=await by(d,id);log(l,d,e?e.lexemeForm.seh:'gone',tree(e),brief(e)?.slice(0,900))}};

const revs=async(d,id)=>{const e=await by(d,id);return e};
const rows=async p=>(await p.locator('main').first().innerText()).replace(/\n+/g,' / ').replace(/ \/ \s+/g,' ').slice(0,700);
const conf=async(p,re)=>{const d=p.getByRole('dialog').or(p.getByRole('alertdialog')).last();const r=d.getByRole('button',{name:re}).first();if(await r.count()){await r.click();await sleep(1500);return true}};

await exchange('A','B'); cli('sync'); await exchange('A','B');
const mw=(await find('B','mwezi'))[0], nk=(await find('B','nkhuku'))[0]; await st('start',mw.id);
const b=await start('B'); const B=b.page; const idx=async l=>{await B.goto('/project/lab/reversal'); await sleep(4000); log(l,await rows(B))};
await idx('before'); await open(B,mw.id); await openMenu(B,/Delete/); await sleep(500); await conf(B,/Delete/); await idx('deleted'); await open(B,mw.id).catch(()=>{}); await sleep(800);
await B.getByRole('button',{name:/^Restore/}).first().click(); await sleep(1500); await conf(B,/Restore/); await st('restored',mw.id); await idx('restored'); await exchange('B','A'); cli('sync'); await exchange('A','B'); cli('sync'); await exchange('A','B'); await st('synced',mw.id); await idx('restored+synced'); cli('check'); cli('replay','B');
await b.ctx.close();
