import {go,step,wait,shot,toasts,find,field,S,dlg,api,openViews,sync} from './lib.mjs';
const p=await go(5902,'/project/sena-3/browse');await wait(6000);
const open=async(w,n=0)=>{const f=p.locator('input.real-input').first();await f.fill(w);await wait(1500);await p.locator('[role=table] [role=row]').nth(n).click();await wait(1500)};
await step(p,'r2 delete',async()=>{await open('kaliboxo');await p.locator('button:has(.i-mdi-dots-vertical)').first().click();await wait(400);await p.getByRole('menuitem',{name:/Delete/}).click();await wait(800);await p.getByRole('alertdialog').or(dlg(p)).last().getByRole('button',{name:/Delete/}).last().click();const o=[];for(let i=0;i<6;i++){await wait(500);o.push(await toasts(p))}return o});
await step(p,'r2 act',async()=>{await p.getByText('Activity').first().click();await wait(3500);return (await p.locator('body').innerText()).slice(200,900)});
await p.b.close();
