import {go,step,wait,shot,toasts,find,field,S,dlg,api,openViews} from './lib.mjs';
const p=await go(5901,'/fwdata/sena-3/browse');await wait(6000);
const open=async w=>{const f=p.locator('input.real-input').first();await f.fill(w);await wait(1500);await p.locator('[role=table] [role=row]').first().click();await wait(1500)};
const pick=async(w,re)=>{await dlg(p).getByRole('textbox').first().fill(w);await wait(1500);await dlg(p).locator('button').filter({hasText:w}).first().click();await wait(600);if(re)await dlg(p).getByText(re).first().click();await wait(300);await shot(p,'l4_pick');const b=dlg(p).getByRole('button',{name:/^Select|^Add|^Save|^Create/}).last();const t=await b.innerText();await b.click();await wait(1500);return t};
await step(p,'l4 component',async()=>{await open('gumanika');await p.getByRole('button',{name:'Component',exact:true}).click();await wait(1000);const t=await pick('gumana',/consultar/);return [t,await field(p,'components').innerText(),await toasts(p)]});
await step(p,'l4 variant',async()=>{await open('gumanya');await p.getByRole('button',{name:/is a variant of/}).click();await wait(1000);await shot(p,'l4_var');const t=await pick('gumana');return [t,await field(p,'variantOf').innerText(),await toasts(p),await p.getByRole('dialog').count()]});
await step(p,'l4 gumana',async()=>{await p.keyboard.press('Escape');await open('gumana');return [await field(p,'variants').innerText(),await field(p,'complexForms').innerText(),(await p.locator('body').innerText()).match(/Sense 1\.1[\s\S]{0,300}/)?.[0]]});
await p.b.close();
