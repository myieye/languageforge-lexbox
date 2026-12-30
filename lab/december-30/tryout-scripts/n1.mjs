import {go,step,wait,shot,toasts,find,field,S,dlg,sync,openViews,manage} from './lib.mjs';
const p=await go(5904,'/',{ctx:{locale:'fr-FR'}});p.me='Anna';const t0=Date.now();
await step(p,'n1 home',async()=>{await wait(6000);return [p.url(),(await p.locator('body').innerText()).slice(0,500)]});
await step(p,'n1 open',async()=>{const t=Date.now();if(!p.url().includes('project'))await p.getByText('sena-3',{exact:true}).first().click();await p.locator('[role=table] [role=row]').first().waitFor({timeout:60000});const d=Date.now()-t;await wait(1500);return [d,p.url(),(await p.locator('body').innerText()).slice(0,900)]});
await p.b.close();
const q=await go(5904,'/project/sena-3/browse',{phone:true});await wait(6000);await shot(q,'n1_phone');
await step(q,'n1 phone menu',async()=>{await q.locator('button:has(.i-mdi-menu)').first().tap();await wait(800)});
await q.b.close();
