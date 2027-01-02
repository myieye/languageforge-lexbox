import {start,shot,sleep,log,words,find,brief,open,openMenu,exchange,put,fld,btns,cli,T} from './lib.mjs'; import fs from 'fs';
const ops=(...l)=>{fs.writeFileSync(T+'/ops.txt',l.join('\n'));return cli('fw','all',T+'/ops.txt')};
const by=async(d,id)=>(await words(d)).find(e=>e.id===id); const tree=e=>e&&e.senses.map(s=>`${s.gloss.en}${s.parentSenseId?'<'+(e.senses.find(x=>x.id===s.parentSenseId)?.gloss.en??'?'):''}`).join(', ');

const gi=async(p,g)=>{const l=p.locator('[data-field-id="gloss"] input');for(let i=0;i<await l.count();i++)if(await l.nth(i).inputValue()===g)return l.nth(i);throw new Error('no gloss '+g)};
const st=async(l,...ids)=>{for(const d of ['A','B'])for(const id of ids){const e=await by(d,id);log(l,d,e?e.lexemeForm.seh:'gone',tree(e),brief(e)?.slice(0,900))}};

await exchange('A','B'); cli('sync'); const mj=(await find('B','mwana'))[0]; const id=mj.id;
ops('sense|mwana|two','sub|mwana|child|baby','sub|mwana|child|boy','sub|mwana|two|two-a','sub|mwana|baby|newborn'); cli('sync'); await exchange('A','B'); await st('start',id);
const b=await start('B'), a=await start('A'); const B=b.page,A=a.page;
await open(B,id); await shot(B,'mv-0'); log(await B.getByRole('button').evaluateAll(x=>x.map(y=>y.getAttribute('aria-label')||y.innerText.trim()).filter(y=>/eaning|ove|rder/.test(y))));
const move=async(p,name,what)=>{const h=p.getByRole('button',{name}).first(); await h.click(); await sleep(500); await shot(p,'mv-menu'); log('menu',await p.getByRole('menuitem').allInnerTexts()); const m=p.getByRole('menuitem',{name:what}); if(await m.count()) await m.first().click(); else await p.keyboard.press('Escape'); await sleep(900)};
await move(B,/Reorder|Move meaning/i,/up|first|1 /i); log('B',tree(await by('B',id)));
// A offline: deletes 'baby' (it has a subsense) and types in 'newborn'; FW nests 'two' under 'child'
await open(A,id); await put(A,await gi(A,'newborn'),'newborn A'); const names=await A.getByRole('button',{name:/^Delete Meaning/}).evaluateAll(x=>x.map(y=>y.getAttribute('aria-label'))); log(names); await A.getByRole('button',{name:'Delete Meaning 1.1',exact:true}).click(); await sleep(500); await A.getByRole('alertdialog').or(A.getByRole('dialog')).last().getByRole('button',{name:/^Delete/}).first().click(); await sleep(900); log('A',tree(await by('A',id)));
ops('nest|mwana|two|child','sub|mwana|baby|infant'); await exchange('B','A','B'); cli('sync'); await exchange('A','B'); cli('sync'); await st('synced',id); ops('tree|mwana'); cli('check'); cli('replay','B'); cli('replay','srv');
await b.ctx.close(); await a.ctx.close();
