import fs from 'node:fs';
import {goP,step,wait,shot,toasts,S,all,word,pid,restart,killBrowser} from './lib.mjs';
// someone new goes through a pasted list, with random trouble. usage: p1.mjs <seed> <count> [resume]
const P=5812,C='farm',seed=+process.argv[2],N=+process.argv[3];let r=seed;const rnd=n=>{r=(r+0x6D2B79F5)|0;let t=Math.imul(r^r>>>15,1|r);t=t+Math.imul(t^t>>>7,61|t)^t;return ((t^t>>>14)>>>0)%n};
const before=await all(P,'Harmony',C);const want=[];const log=[];
let p=await goP(P,'/project/'+C+'/add-words','p1');await wait(6000);
const prompts=Array.from({length:N},(_,i)=>`meaning ${seed}-${i}`);
const cur=async()=>(await p.getByTestId('prompt').textContent({timeout:8000}).catch(()=>null));
await step(p,'open list',async()=>{await p.getByTitle('List of meanings',{exact:true}).tap().catch(()=>p.getByTitle('Another list of meanings').tap());await wait(500);if(!await p.locator('#word-list-text').isVisible())await p.getByTitle('Another list of meanings').tap();await p.locator('#word-list-text').fill(prompts.join('\n'));await p.getByRole('button',{name:/Start with/}).tap();await wait(800);await p.getByTitle('Type a word').tap({timeout:1500}).catch(()=>{});return cur()});
await shot(p,'p1_list');
const box=()=>p.locator('input[id^="add-word"], #add-word').first();
const reopen=async()=>{p=await goP(P,'/project/'+C+'/add-words','p1');await wait(5000);await p.getByTitle('Type a word').tap({timeout:1500}).catch(()=>{})};
const srvUp=async()=>{for(let i=0;i<60;i++){try{const x=await fetch(`http://localhost:${P}/api/mini-lcm/Harmony/${C}/entries?count=1`);if(x.ok)return}catch{}await wait(500)}throw new Error('server')};
const ensure=async()=>{try{pid(P)}catch{restart('B',P)}await srvUp()};let frozen=null;const thaw=()=>{if(frozen){try{process.kill(frozen,'SIGCONT')}catch{}frozen=null}};
for(let i=0;i<N;i++){try{
  const g=await cur();if(g==null){log.push('no prompt '+(await p.locator('body').innerText()).replace(/\s+/g,' ').slice(0,200));await shot(p,'p1_noprompt'+i);break}
  const trouble=['','','freeze','','killsrv','killbrowser','reload','both'][rnd(8)];const act=['enter','enter','arrow','photo','photo+word','rec','skip','two'][rnd(8)];const w=`w${seed}x${i}`;
  log.push(`${i} ${g} ${act} ${trouble}`);
  if(trouble==='freeze'||trouble==='both'){frozen=pid(P);process.kill(frozen,'SIGSTOP')}
  if(act==='enter'){await box().tap();await p.keyboard.type(w,{delay:15});await p.keyboard.press('Enter');want.push([w,g,0,0])}
  if(act==='two'){await box().tap();for(const x of ['a','b']){await p.keyboard.type(w+x,{delay:15});await p.keyboard.press('Enter');want.push([w+x,g,0,0]);await wait(rnd(400))}}
  if(act==='photo'||act==='photo+word'){await p.getByTestId('photo-file').setInputFiles(S+'/T/media/photo.jpg');await wait(500+rnd(900));if(act==='photo')want.push(['',g,1,0])}
  if(act==='photo+word'){await box().tap();await p.keyboard.type(w,{delay:15});await p.keyboard.press('Enter');want.push([w,g,1,0])}
  if(act==='rec'){await p.getByRole('button',{name:'Record a word'}).tap();await wait(1200);await p.getByRole('button',{name:'Stop recording'}).tap();await wait(900);want.push(['',g,0,1])}
  if(act==='arrow'){await box().tap();await p.keyboard.type(w,{delay:15});want.push([w,g,0,0])}
  await wait(rnd(3)*150);
  if(trouble==='killsrv'){process.kill(pid(P),'SIGKILL');await wait(400)}
  if(act==='arrow'||rnd(2)){await p.getByTitle('Next').tap();await wait(rnd(3)*200)}
  if(trouble==='killbrowser'||trouble==='both'){await wait(150);killBrowser(p);await wait(800)}
  if(trouble==='reload'){await p.reload();await wait(3000)}
  if(trouble==='killsrv'){restart('B',P);await srvUp();await wait(3000)}
  if(trouble==='both'){process.kill(frozen,'SIGKILL');frozen=null;restart('B',P);await srvUp()}
  if(trouble==='freeze'){await wait(1500);thaw();await wait(1500)}
  if(trouble==='killbrowser'||trouble==='both')await reopen();
  if(await cur()===g){await p.getByTitle('Next').tap();await wait(300)}
}catch(e){log.push('  EXC '+e.message.split('\n')[0]);await shot(p,'p1_exc'+i).catch(()=>{});thaw();await ensure();await p.c.close().catch(()=>{});await reopen().catch(e=>log.push('  reopen '+e.message.split('\n')[0]));}}
thaw();await ensure();
await wait(6000);await shot(p,'p1_end');log.push('toasts '+JSON.stringify(await toasts(p)));
const after=await all(P,'Harmony',C);const fresh=Object.entries(after).filter(([id])=>!before[id]).map(([,e])=>[e.lex.seh??'',e.s[0]?.g.en??'',e.s[0]?.pic??0,Object.keys({...e.lex,...e.cit}).some(k=>/audio/.test(k))?1:0,e.s.length]);
console.log(log.join('\n'));
const key=x=>x.slice(0,4).join('|');const f=fresh.map(key),wn=want.map(key);
console.log('typed',wn.length,'stored',f.length);for(const x of wn){const i=f.indexOf(x);if(i<0)console.log('MISSING',x);else f.splice(i,1)}for(const x of f)console.log('EXTRA',x);
fs.appendFileSync(S+'/typed-farm.jsonl',want.map(x=>JSON.stringify(x)+'\n').join(''));await p.b.close();
