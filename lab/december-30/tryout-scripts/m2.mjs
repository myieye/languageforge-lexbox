import {go,step,wait,shot,toasts,find,field,S} from './lib.mjs';
const p=await go(5901,'/project/sena-3/browse');await wait(6000);
const dlg=()=>p.getByRole('dialog').last();
const manage=async()=>{await p.locator('button:has(.i-mdi-layers)').first().click();await wait(600);await p.getByText(/Manage views/i).click();await wait(1000)};
await step(p,'m2 create',async()=>{await manage();await p.getByRole('button',{name:/New Custom View/i}).click();await wait(800);
 await dlg().getByRole('textbox').first().fill('Team view');
 const keep=['Word','Gloss','Definition','Sentence','Part of speech'];
 for(const cb of await dlg().getByRole('checkbox').all()){const t=(await cb.evaluate(e=>(e.closest('label')??e.parentElement).innerText)).trim().split('\n')[0];
   const on=await cb.getAttribute('aria-checked')==='true'||await cb.getAttribute('data-state')==='checked';if(on&&!keep.includes(t)&&await cb.isEnabled())await cb.click()}
 return (await dlg().innerText()).replace(/\s*\n\s*/g,' | ')});
await step(p,'m2 lock',async()=>{const b=dlg().getByRole('button',{name:/Can be edited|Read-only/});const n=await b.count();const names=[];for(let i=0;i<n;i++)names.push(await b.nth(i).getAttribute('aria-label')??await b.nth(i).innerText());await b.nth(0).click();await b.nth(1).click();return names});
await step(p,'m2 save',async()=>{await dlg().getByRole('button',{name:/Create View|Save View/}).click();await wait(1500);return [await toasts(p),(await dlg().innerText())]});
await step(p,'m2 default',async()=>{await dlg().getByRole('combobox').or(dlg().locator('[aria-haspopup=listbox]')).first().click();await wait(500);await shot(p,'m2_select');await p.getByRole('option',{name:/Team view/}).click();await wait(1000);return [await toasts(p),(await dlg().innerText())]});
await step(p,'m2 closed',async()=>{await p.keyboard.press('Escape');await wait(700);await p.locator('button:has(.i-mdi-layers)').first().click();await wait(500);return await p.getByRole('radio').evaluateAll(r=>r.map(x=>x.getAttribute('data-state')+x.closest('label').innerText))});
await p.reload();await wait(5000);await find(p,'ambuka');
await step(p,'m2 after',async()=>{});
await step(p,'m2 lockclick',async()=>{await p.locator('button:has(.i-mdi-lock-outline)').first().click();await wait(600)});
await p.b.close();
