import {go,step,wait,shot,toasts,find,field,S,sync,manage,dlg} from './lib.mjs';
const p=await go(5901,'/project/sena-3/browse');p.me='Manager';await wait(5000);
await step(p,'m3 lock',async()=>{await manage(p);await dlg(p).getByRole('button',{name:/Edit/}).last().click();await wait(700);await dlg(p).getByRole('button',{name:'Word: can be edited'}).click();await dlg(p).getByRole('button',{name:'Gloss: can be edited'}).click()});
await step(p,'m3 save',async()=>{await dlg(p).getByRole('button',{name:/Save View/}).click();await wait(1500);return [await toasts(p),(await dlg(p).innerText()).slice(0,300)]});
await p.keyboard.press('Escape');
await find(p,'ambuka');
await step(p,'m3 after',async()=>{await p.locator('button:has(.i-mdi-lock-outline)').first().click();await wait(600);return await p.locator('[role=tooltip],[data-popover-content]').allInnerTexts()});
await step(p,'m3 sync',async()=>sync(p));
await p.b.close();
const q=await go(5902,'/',{phone:true});q.me='Phone';await wait(6000);await shot(q,'m3_phonehome');
await step(q,'m3 phone get',async()=>{await getP(q)});
async function getP(q){const {getProject}=await import('./lib.mjs');await getProject(q,S+'/folder');}
await step(q,'m3 phone opened',async()=>q.url()+(await q.locator('body').innerText()).slice(0,600));
await q.b.close();
