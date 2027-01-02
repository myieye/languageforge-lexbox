import {execFile} from 'node:child_process';import fs from 'node:fs';
import {go,wait,shot,S,all,word,pid,restart} from './lib.mjs';
// random work of two people in two windows, with syncs, stalls and kills. Every typed text must be stored, or named in a message. soak.mjs <seed> <steps> <A|B> <code>
const [,,seed,steps,A,C]=process.argv;const P=A==='A'?5811:5812;let r=+seed*7919;const rnd=n=>{r=(r+0x6D2B79F5)|0;let t=Math.imul(r^r>>>15,1|r);t=t+Math.imul(t^t>>>7,61|t)^t;return ((t^t>>>14)>>>0)%n};
const sh=(...a)=>new Promise(d=>execFile(S+'/t.sh',a,{encoding:'utf8',maxBuffer:1e8},(e,o)=>d((o||'').split('\n').filter(x=>/SYNC|rror|xcept/.test(x)).join(' ').slice(0,200))));
const fwsync=()=>new Promise(d=>execFile(S+'/fwsync.sh',[A,C],{encoding:'utf8',maxBuffer:1e8},(e,o)=>d((o||'').replace(/\n/g,' ').slice(0,300))));
const start=await all(P,'Harmony',C);const ids=Object.keys(start).filter(i=>start[i].s.length&&word(start[i])).filter((_,i)=>i%7===+seed%7).slice(0,4);
const says=[];const log=[];const mk=async phone=>{const p=await go(P,'/',{phone});await p.exposeFunction('said',t=>says.push(t));await p.addInitScript(()=>{new MutationObserver(m=>{for(const x of m)for(const n of x.addedNodes){const e=n.nodeType===1&&(n.matches?.('[data-sonner-toast]')?n:n.querySelector?.('[data-sonner-toast]'));if(e)setTimeout(()=>window.said(e.innerText.replace(/\s+/g,' ')),50)}}).observe(document,{childList:true,subtree:true})});return p};
const W=[await mk(false),await mk(true)];const at=[0,0];
const url=id=>`http://localhost:${P}/project/${C}/browse?entryId=${id}&entryOpen=true`;
const open=async(i,id)=>{at[i]=id;await W[i].goto(url(id));await W[i].locator('[data-field-id="lexemeForm"]').first().waitFor({timeout:30000}).catch(()=>{});await wait(500)};
for(const i of [0,1])await open(i,ids[i]);
const up=async()=>{for(let i=0;i<80;i++){try{if((await fetch(`http://localhost:${P}/api/mini-lcm/Harmony/${C}/entries?count=1`)).ok)return}catch{}await wait(400)}throw new Error('server')};
const typed=[];let syncing=null;let frozen=null;let killed=0;
const thaw=()=>{if(frozen){process.kill(frozen,'SIGCONT');frozen=null}};
const confirm=async p=>{await p.getByRole('alertdialog').getByRole('button',{name:/^(Delete|Remove)/}).click()};
for(let n=0;n<+steps;n++){const i=rnd(2),p=W[i];p.setDefaultTimeout(4000);const k=p.keyboard;const o=rnd(100);let what='';
 try{
  if(o<55){const fs=p.locator('main [data-field-id] input:not([type=checkbox]):not([readonly]), main [data-field-id] [contenteditable=true]');const c=await fs.count();if(!c){what='no fields';await open(i,ids[rnd(ids.length)])}else{const l=fs.nth(rnd(c));const tok=` T${seed}n${n}`;const fid=await l.evaluate(e=>e.closest('[data-field-id]').dataset.fieldId);await l.click();await k.press('End');await k.type(tok,{delay:10});const leave=rnd(3);typed.push({tok:tok.trim(),fid,id:at[i],i,n});what=`type ${tok} ${fid} ${leave?'leave':'stay'}`;if(leave){await k.press('Tab');await wait(rnd(3)*150)}}}
  else if(o<63){const id=ids[rnd(ids.length)];what='open '+id.slice(0,4);if(rnd(2))await open(i,id);else{const b=p.getByRole('button',{name:'Next word'});if(await b.count()&&await b.isEnabled()){await b.click();await wait(700);at[i]=new URL(p.url()).searchParams.get('entryId')}}}
  else if(o<68){what='add meaning';await p.getByRole('button',{name:/^Add meaning$/}).click();await wait(500);const t=`T${seed}n${n}`;await k.type(t);typed.push({tok:t,fid:'new',id:at[i],i,n});await p.getByRole('dialog').getByRole('button',{name:/^Add/}).last().click();await wait(500);what+=' '+t}
  else if(o<73){what='add example';await p.getByRole('button',{name:/^Add example$/}).first().click();await wait(500);const t=`T${seed}n${n}`;await p.getByRole('dialog').locator('[data-field-id="sentence"]').locator('input,[contenteditable=true]').first().click();await k.type(t);typed.push({tok:t,fid:'newex',id:at[i],i,n});await p.getByRole('dialog').getByRole('button',{name:/^Add/}).last().click();await wait(500);what+=' '+t}
  else if(o<78){what='move';const m=p.getByRole('button',{name:/^Move (Meaning|Example)/});const c=await m.count();if(c){await m.nth(rnd(c)).click();await wait(400);const it=p.getByRole('menuitem');await it.nth(rnd(await it.count())).click();await wait(300)}}
  else if(o<82){what='delete';const m=p.getByRole('button',{name:/^Delete (Meaning|Example)/});const c=await m.count();if(c>1){const t=m.nth(rnd(c));what+=' '+await t.getAttribute('title');const s=await t.evaluate(()=>'');await t.click();await wait(rnd(3)*400);const txt=await p.locator('main').last().innerText().catch(()=>'');await confirm(p);await wait(400);typed.push({del:what,id:at[i],n})}}
  else if(o<87){what='freeze 2s';if(!syncing){frozen=pid(P);process.kill(frozen,'SIGSTOP');setTimeout(thaw,2000+rnd(1500))}}
  else if(o<89){what='kill';thaw();if(!syncing){process.kill(pid(P),'SIGKILL');await wait(rnd(1500));restart(A,P);await up();await wait(6000);killed++}}
  else if(o<93){what='sync';if(!syncing)syncing=fwsync().then(x=>{log.push('    '+x);syncing=null})}
  else if(o<96){what='wait';await wait(500)}
  else {what='reload';await p.reload();await wait(1500)}
 }catch(e){what+=' EXC '+e.message.split('\n')[0].slice(0,90);await shot(p,`soak${seed}_${n}`).catch(()=>{});for(let x=0;x<3&&await p.getByRole('dialog').or(p.getByRole('alertdialog')).count().catch(()=>0);x++){await k.press('Escape').catch(()=>{});await wait(300)}if(!p.url().includes(C))await open(i,ids[0]).catch(()=>{})}
 log.push(`${n} w${i} ${at[i]?.slice(0,4)} ${what}`)}
thaw();await syncing;for(const p of W){await p.keyboard.press('Tab').catch(()=>{});}await wait(3500);
const end=JSON.stringify(await (await fetch(`http://localhost:${P}/api/mini-lcm/Harmony/${C}/entries?count=100000`)).json());const sa=says.join('\n');
fs.writeFileSync(`${S}/soak-${seed}.log`,log.join('\n')+'\nSAID\n'+sa);
const toks=typed.filter(t=>t.tok);const miss=toks.filter(t=>!new RegExp(t.tok+'(?!\\d)').test(end)&&!new RegExp(t.tok+'(?!\\d)').test(sa));
console.log(`seed ${seed}: typed ${toks.length}, not in the project and not named ${miss.length}, killed ${killed}, said ${says.length}`);for(const m of miss)console.log('  ',JSON.stringify(m),log.find(l=>l.startsWith(m.n+' ')));for(const t of typed.filter(t=>t.del))console.log('   DEL',t.n,t.id?.slice(0,4),t.del);
for(const p of W)await p.b.close();
