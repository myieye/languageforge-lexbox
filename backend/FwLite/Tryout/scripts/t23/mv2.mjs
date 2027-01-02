import {start,shot,sleep,log,words,find,brief,open,openMenu,exchange,put,fld,btns,cli,T} from './lib.mjs'; import fs from 'fs';
const ops=(...l)=>{fs.writeFileSync(T+'/ops.txt',l.join('\n'));return cli('fw','all',T+'/ops.txt')};
const by=async(d,id)=>(await words(d)).find(e=>e.id===id); const tree=e=>e&&e.senses.map(s=>`${s.gloss.en}${s.parentSenseId?'<'+(e.senses.find(x=>x.id===s.parentSenseId)?.gloss.en??'?'):''}`).join(', ');

const gi=async(p,g)=>{const l=p.locator('[data-field-id="gloss"] input');for(let i=0;i<await l.count();i++)if(await l.nth(i).inputValue()===g)return l.nth(i);throw new Error('no gloss '+g)};
const st=async(l,...ids)=>{for(const d of ['A','B'])for(const id of ids){const e=await by(d,id);log(l,d,e?e.lexemeForm.seh:'gone',tree(e),brief(e)?.slice(0,900))}};

await exchange('A','B'); cli('sync'); const mj=(await find('B','mwana'))[0]; const id=mj.id;


const b=await start('B'); const B=b.page;
const go=async(n,item)=>{await open(B,id); const bs=B.getByRole('button',{name:/Reorder|Move meaning/i}); await bs.first().waitFor(); const h=bs.nth(n); await h.click(); await sleep(500); const it=B.getByRole('menuitem'); const l=(await it.allInnerTexts()).map(x=>x.replace(/\s+/g,' ')); await it.nth(item).click(); await sleep(1200); log(`item ${n} to ${l[item]}:`,tree(await by('B',id))); await exchange('B'); cli('sync'); await exchange('B'); log('  synced',tree(await by('B',id))); log(cli('fw','tree','mwana'))};
await go(1,7); cli("check");
await b.ctx.close();
