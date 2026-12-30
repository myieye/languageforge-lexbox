import {go,step,wait,shot,toasts,S,all,word,diff,act,tabTo,lock,dlg,api} from './lib.mjs';
import {DatabaseSync} from 'node:sqlite';
const P=5911,C='sena-3';let b=await all(P,'Harmony',C);const D=async l=>{const n=await all(P,'Harmony',C);console.log('  DB',l);for(const d of diff(b,n))console.log('     ',d);b=n};
const p=await go(P,'/project/'+C+'/browse');p.me='Rev';await p.locator('[role=table] [role=row]').first().waitFor({timeout:60000});await wait(1500);const k=p.keyboard;
const open=async w=>{await k.press('Control+f');await k.type(w,{delay:35});await k.press('ArrowDown');for(let i=0;i<300;i++){const a=await act(p);if(a.tag==='BUTTON'&&a.label.startsWith(w))break;await wait(20)}await k.press('Enter');await wait(700)};
const bar=async()=>(await p.getByTestId('review-bar').innerText().catch(()=>'-')).replace(/\s+/g,' ');
const title=()=>p.locator('h1,h2').filter({visible:true}).first().innerText();
await step(p,'a6 first mark by menu',async()=>{await open('khumi');await p.locator('button:has(.i-mdi-dots-vertical)').first().focus();await k.press('Enter');await wait(400);const m=await p.getByRole('menuitem').allInnerTexts();for(let i=0;i<12;i++){if((await act(p)).label.includes('Mark reviewed'))break;await k.press('ArrowDown')}await k.press('Enter');await wait(1500);return [m.map(x=>x.trim()),await bar(),await p.getByRole('dialog').allInnerTexts()]});
await step(p,'a6 name',async()=>{const d=p.getByRole('dialog');if(await d.count()){await k.type('Rev Iser');await k.press('Enter');await wait(1500)}return bar()});
await step(p,'a6 filter to review',async()=>{await k.press('Control+f');await k.press('Control+a');await k.press('Delete');await wait(800);await tabTo(p,a=>/ilter/.test(a.label)&&a.tag==='BUTTON');await k.press('Enter');await wait(800);const s=p.getByRole('switch',{name:/To review/});await tabTo(p,a=>a.tag==='BUTTON'&&/To review/.test(a.label)).catch(async()=>{console.log('   not by tab');await s.focus()});await k.press('Space');await wait(400);await k.press('Escape');await wait(1200);return (await p.locator('body').innerText()).replace(/\s+/g,' ').slice(200,420)});
const marks=[];
await step(p,'a6 seven words',async()=>{await k.press('Control+f');await k.press('ArrowDown');await wait(600);await k.press('Enter');await wait(1000);const o=[];
 for(let i=0;i<7;i++){const w=await title();if(i===3){await tabTo(p,a=>a.f==='gloss');await k.press('End');await k.type(' fix3')}
  await tabTo(p,a=>/Mark reviewed/.test(a.label),80,i===3?'Shift+Tab':'Tab');await k.press('Enter');await wait(i<4?900:120);o.push([w,(await bar()).slice(0,120)])}await wait(1500);o.push(await title(),await act(p));return o});await D('marked');
await step(p,'a6 undo last',async()=>{await tabTo(p,a=>/^Undo/.test(a.label));await k.press('Enter');await wait(1500);return [await title(),await bar()]});
await step(p,'a6 undo mistake',async()=>{await tabTo(p,a=>a.f==='gloss');const a0=await act(p);await k.press('Control+a');await k.press('Delete');await k.type('oops');await k.press('Control+z');await k.press('Control+z');await k.press('Control+z');const a1=await act(p);await k.press('Tab');await wait(1200);return [a0,a1]});await D('undo');
await p.b.close();
const db=new DatabaseSync(S+'/A/projects/sena-3.sqlite',{readOnly:true});const ts=db.prepare("select name from sqlite_master where name like '%eview%'").all();console.log(ts);for(const t of ts)try{console.log(JSON.stringify(db.prepare('select * from "'+t.name+'"').all()).slice(0,2500))}catch{}
