import {go,step,wait,shot,toasts,S,all,word,diff,act,find,field,dlg,api,manage} from './lib.mjs';
const P=5911,C='sena-3';let b=await all(P,'Harmony',C);const D=async l=>{const n=await all(P,'Harmony',C);console.log('  DB',l);for(const d of diff(b,n))console.log('     ',d.slice(0,700));b=n};
const p=await go(P,'/project/'+C+'/browse');await p.locator('[role=table] [role=row]').first().waitFor({timeout:60000});await wait(1500);const k=p.keyboard;
const T=async l=>(await l.innerText()).replace(/\s+/g,' ').slice(0,900);
const menu=async re=>{await p.locator('button:has(.i-mdi-dots-vertical)').first().click();await wait(400);await p.getByRole('menuitem',{name:re}).click();await wait(1200)};
const J=x=>JSON.stringify(x);
const cm=async()=>{const {DatabaseSync}=await import('node:sqlite');const db=new DatabaseSync(S+'/A/projects/sena-3.sqlite',{readOnly:true});for(const t of ['CommentThread','UserComment','Comment'])try{console.log('   ',t,J(db.prepare('select * from "'+t+'"').all()).slice(0,900))}catch{}};

for(const i of [1,0])await step(p,'m6 restore meaning '+i,async()=>{await p.getByText('Activity',{exact:true}).first().click();await wait(2500);await p.getByText(/Deleted meaning/).nth(i).click();await wait(1000);await p.getByRole('button',{name:/^\W*History/}).click();await wait(1500);await shot(p,'m6_h'+i);const n=(await dlg(p).getByRole('button').allInnerTexts()).map(x=>x.trim().slice(0,40));await dlg(p).getByRole('button',{name:/Restore|Undo/}).first().click();await wait(1200);await shot(p,'m6_r'+i);const t=await T(dlg(p)).catch(()=>'-');const b=dlg(p).getByRole('button',{name:/^\W*(Restore|Undo)/});if(await b.count())await b.last().click();await wait(1500);await k.press('Escape');return [n,t,await toasts(p),p.url()]});await D('restored');await cm();
await step(p,'m6 back',async()=>{if(await p.getByRole('dialog').count())await k.press('Escape');await p.getByText('Browse',{exact:true}).first().click();await wait(900);await find(p,'gerego');await wait(1000);await shot(p,'m6_b');return p.getByRole('button',{name:/Comment on|comment/i}).evaluateAll(x=>x.map(e=>(e.getAttribute('aria-label')||e.title)+e.innerText))});
await p.b.close();
