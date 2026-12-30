import {go,step,wait,shot,toasts,find,field,S,dlg,api,openViews,sync} from './lib.mjs';
for (const [port,path] of [[5902,'/project/sena-3/browse'],[5901,'/fwdata/sena-3/browse']]){
const p=await go(port,path);await wait(6000);
const open=async(w,n=0)=>{const f=p.locator('input.real-input').first();await f.fill(w);await wait(1500);await p.locator('[role=table] [role=row]').nth(n).click();await wait(1500)};
const T=async()=>(await p.locator('body').innerText()).replace(/\s*\n\s*/g,'|').match(/guman[^|]*\|[\s\S]{0,250}/)?.[0];
await step(p,'g1 move '+port,async()=>{await open('gumana');const b=p.locator('button:has([class*=arrow-down])');console.log(await b.evaluateAll(x=>x.map(e=>(e.title||e.ariaLabel)+e.innerHTML.slice(0,80))));const g=async()=>await p.locator('[data-field-id=gloss] input').evaluateAll(x=>x.map(i=>i.value));const a=await g();await p.locator('button:has(.i-mdi-arrow-down-bold)').first().click();await wait(1000);await shot(p,'g1_menu'+port);const it=p.getByRole('menuitem').or(p.getByRole('option'));const m=await it.allInnerTexts();if(m.length)await it.last().click();await wait(2000);console.log(m);return [a,await g(),await toasts(p)]});
await p.b.close();}
