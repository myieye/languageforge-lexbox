import {execFileSync} from 'node:child_process';
import {go,step,wait,shot,toasts,S,all,word,diff,act,dlg,pid,restart} from './lib.mjs';
// typing while the sync with FieldWorks runs beside it
const P=5812,C='farm';let b=await all(P,'Harmony',C);
const D=async l=>{const n=await all(P,'Harmony',C);console.log('  DB',l);for(const d of diff(b,n))console.log('     ',d.slice(0,300));b=n;return n};
const T=async l=>(await l.innerText()).replace(/\s+/g,' ').slice(0,500);
const idOf=w=>Object.keys(b).find(i=>word(b[i])===w);
const sh=(...a)=>console.log('  $',a.join(' '),execFileSync(S+'/t.sh',a,{encoding:'utf8'}).split('\n').filter(x=>/SYNC|rror|xcept/.test(x)).join(' ').slice(0,300));
const sync=()=>sh('sync',S+'/B/projects',C,C);
const open=async(p,w)=>{await p.goto(`http://localhost:${P}/project/${C}/browse?entryId=${idOf(w)}&entryOpen=true`);await p.locator('[data-field-id="lexemeForm"]').first().waitFor();await wait(900)};
const f=(pg,id,n=0,i=0)=>pg.locator(`[data-field-id="${id}"]`).nth(n).locator('input:not([type=checkbox]),[contenteditable=true]').nth(i);
const ty=async(pg,l,s,leave=true)=>{await l.click();await pg.keyboard.press('End');await pg.keyboard.type(s,{delay:15});if(leave){await pg.keyboard.press('Tab');await wait(700)}};
const ps=[];for(const w of ['njira','w1x2a','nyumba','w1x2b']){const p=await go(P,'/');await open(p,w);ps.push(p)}
sync();
const [a,c,d,e]=ps;
await ty(a,f(a,'gloss'),' LITE',false);await ty(c,f(c,'gloss'),' LITE',false);await ty(d,f(d,'sentence'),' LITE',false);await ty(e,f(e,'gloss'),' LITE',false);
sh('fwedit',C,'njira','def=fw def njira','note=fw note njira');sh('fwedit',C,'w1x2a','delete');sh('fwedit',C,'nyumba','delex','gloss=fw house');sh('fwedit',C,'w1x2b','delsense=0');sync();await D('after the sync, still typing');
for(const [i,p] of ps.entries()){await step(p,'8 leave '+['njira','w1x2a','nyumba','w1x2b'][i],async()=>{await p.keyboard.press('Tab');await wait(2000);await shot(p,'p8_'+i);return [await toasts(p),await T(p.locator('header').last())]})}
await D('left the fields');
for(const p of ps){await p.reload().catch(()=>{});await wait(1500)}await wait(2000);for(const [i,p] of ps.entries())console.log(i,await toasts(p),await T(p.locator('header').last()).catch(()=>'-'));
for(const p of ps)await p.b.close();
