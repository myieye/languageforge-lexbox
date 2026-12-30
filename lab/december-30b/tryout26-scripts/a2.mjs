import fs from 'node:fs';
import {go,step,wait,shot,toasts,S,all,word,diff,act,tabTo} from './lib.mjs';
const P=5911,C='sena-3';const before=await all(P,'Harmony',C);fs.writeFileSync('a2.before.json',JSON.stringify(before));
const count={};for(const e of Object.values(before))count[word(e)]=(count[word(e)]??0)+1;
const picks=Object.entries(before).filter(([,e])=>e.mt==='Stem'&&e.s.length>=1&&e.s[0].g.en&&e.s[0].pos&&/^[a-z]{5,}$/.test(word(e))&&count[word(e)]===1&&!Object.keys(e.cit).length).slice(10,50);
const p=await go(P,'/project/'+C+'/browse');await p.locator('[role=table] [role=row]').first().waitFor({timeout:60000});await wait(2000);
const want=structuredClone(before);let slow=[];const foc=[];const k=p.keyboard;const t0=Date.now();
for(let i=0;i<picks.length;i++){const [id,e]=picks[i];const w=word(e);try{
 await k.press('Control+f');await k.type(w,{delay:35});await k.press('ArrowDown');
 const td=Date.now();for(;;){const x=await act(p);if(x.tag==='BUTTON'&&x.label.startsWith(w))break;if(Date.now()-td>6000)throw new Error('no row '+JSON.stringify(x));await wait(15)}foc.push(Date.now()-td);await k.press('Enter');
 let a;const t=Date.now();for(;;){a=await act(p);if(a.f==='lexemeForm')break;if(Date.now()-t>6000)throw new Error('focus stayed at '+JSON.stringify(a));await wait(20)}
 if(a.v!==w){slow.push([w,a.v]);if(a.v!==w){await k.press('Control+f');await wait(1200);await k.press('ArrowDown');await k.press('Enter');await wait(900);a=await act(p);console.log('second try',w,a.v)}}
 let n=0;a=await tabTo(p,a=>a.f==='gloss');await k.press('Tab');a=await act(p);
 if(a.f!=='gloss')throw new Error('no en gloss '+JSON.stringify(a));
 await k.press('End');await k.type(' r'+i,{delay:20});want[id].s[0].g.en=e.s[0].g.en+' r'+i;
 if(i%4===1){await tabTo(p,a=>a.f==='semanticDomains'&&a.tag==='BUTTON');await k.type('4.1.9',{delay:30});await wait(i%8===1?0:600);await k.press('Enter');await k.press('Escape');want[id].s[0].dom='ADD'}
 if(i%4===2){await tabTo(p,a=>a.f==='partOfSpeechId'&&a.tag==='BUTTON');await k.type(i%8===2?'Adv':'Nome',{delay:30});await k.press('Enter');want[id].s[0].pos='CH'}
 }catch(x){console.log('FAIL',i,w,x.message);await shot(p,'a2_fail'+i)}
}
console.log('time',Date.now()-t0);await wait(3000);await shot(p,'a2_end');console.log('down->row ms',foc.join(' '));console.log('wrong word opened',slow,await toasts(p));
const after=await all(P,'Harmony',C);for(const d of diff(want,after))console.log(d);
await p.b.close();
