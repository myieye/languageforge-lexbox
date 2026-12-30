import {go,step,wait,shot,toasts,S,all,word,diff,act,find,field,dlg,api,manage} from './lib.mjs';
const P=5911,C='senafw',K='FwData';let b=await all(P,K,C);const D=async l=>{const n=await all(P,K,C);console.log('  DB',l);for(const d of diff(b,n))console.log('     ',d.slice(0,700));b=n};
const p=await go(P,'/fwdata/'+C+'/browse');await p.locator('[role=table] [role=row]').first().waitFor({timeout:60000});await wait(1500);const k=p.keyboard;
const T=async l=>(await l.innerText()).replace(/\s+/g,' ').slice(0,900);
const menu=async re=>{await p.locator('button:has(.i-mdi-dots-vertical)').first().click();await wait(400);await p.getByRole('menuitem',{name:re}).click();await wait(1200)};
await step(p,'f1 dupes',async()=>{await p.getByText('Possible duplicates',{exact:true}).first().click();await wait(4000);await shot(p,'f1_d');return T(p.locator('main').last())});
await step(p,'f1 open first',async()=>{const b=await p.locator('main').last().getByRole('button').allInnerTexts();return b.slice(0,30).map(x=>x.replace(/\s+/g,' ').slice(0,50))});
await p.b.close();
