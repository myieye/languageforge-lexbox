import {go,step,wait,shot,toasts,find,field,S,dlg,api} from './lib.mjs';
const p=await go(5911,'/project/sena-3/browse');const act=()=>p.evaluate(()=>{const e=document.activeElement;const f=e?.closest('[data-field-id]')?.getAttribute('data-field-id');return (e?.tagName+'|'+(e?.getAttribute('aria-label')||e?.getAttribute('title')||e?.innerText||'').slice(0,40)+'|'+(f??'')+'|'+(e?.value??''))});
await p.locator('[role=table] [role=row]').first().waitFor({timeout:60000});await wait(2500);await shot(p,'a0');
await step(p,'a0 dlg',async()=>[await p.getByRole('dialog').allInnerTexts(),await act()]);
await p.keyboard.press('Escape');
await step(p,'a0 tabs',async()=>{const f=p.locator('input.real-input').first();await f.focus();await p.keyboard.type('amb');await wait(1500);const o=[await act()];await p.keyboard.press('ArrowDown');await wait(300);o.push(await act());await p.keyboard.press('Enter');await wait(1500);o.push(await act());for(let i=0;i<30;i++){await p.keyboard.press('Tab');o.push(await act())}return o});
await p.b.close();
