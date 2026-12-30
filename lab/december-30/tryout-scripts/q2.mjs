import {go,step,wait,shot,toasts,find,field,S,dlg,sync,openViews,manage} from './lib.mjs';
const p=await go(5901,'/project/kula/browse');await wait(5000);
const mk=async(name,keep)=>{await manage(p);await dlg(p).getByRole('button',{name:/New Custom View/i}).click();await wait(800);await dlg(p).getByRole('textbox').first().fill(name);
 for(const cb of await dlg(p).getByRole('checkbox').all()){const t=(await cb.evaluate(e=>(e.closest('label')??e.parentElement).innerText)).trim().split('\n')[0];const on=await cb.getAttribute('data-state')==='checked'||await cb.getAttribute('aria-checked')==='true';if(on&&!keep.includes(t)&&await cb.isEnabled())await cb.click()}
 await shot(p,'q2_form_'+name);await dlg(p).getByRole('button',{name:/Create View/}).click();await wait(1500);const t=(await dlg(p).innerText()).slice(0,200);await p.keyboard.press('Escape');await wait(400);return t};
for(const [n,k] of [['OnlyDisplay',['Display as','Gloss']],['OnlyExample',['Sentence']],['OnlyGlossRO',['Word','Gloss']]]){
 await step(p,'q2 mk '+n,()=>mk(n,k));
 await step(p,'q2 entry '+n,async()=>{await p.locator('[role=table] [role=row]').nth(4).click();await wait(1200);return (await p.locator('[data-field-id]').evaluateAll(x=>x.filter(e=>e.checkVisibility()).map(e=>e.dataset.fieldId))).join(' ')});
 await step(p,'q2 new '+n,async()=>{await p.getByRole('button',{name:/^New (Word|Entry)$/}).first().click();await wait(1000);const f=await dlg(p).locator('[data-field-id]').evaluateAll(x=>x.filter(e=>e.checkVisibility()).map(e=>e.dataset.fieldId));return f.join(' ')});
 await p.keyboard.press('Escape');await wait(500);}
await step(p,'q2 none',()=>mk('Nothing',[]));
await p.b.close();
