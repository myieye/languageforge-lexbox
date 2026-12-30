import {go,step,wait,shot,toasts,find,field,S,dlg,sync,getProject,openViews,manage} from './lib.mjs';
const p=await go(5903,'/');p.me='Anna';await wait(7000);await p.goto('http://localhost:5903/project/sena-3/browse');await wait(6000);
await step(p,'d1 view',async()=>{await manage(p);await p.getByRole('button',{name:/New|Create/}).last().click();await wait(800);await dlg(p).getByRole('textbox').first().fill('Old view');await dlg(p).getByRole('button',{name:/Create|Save/}).last().click();await wait(1200);return await dlg(p).innerText()});await p.keyboard.press('Escape');
await step(p,'d1 pick',async()=>{await openViews(p);await p.getByRole('radio').nth(0).click();await wait(500);return await p.getByRole('radio').allInnerTexts()});await p.keyboard.press('Escape');
await step(p,'d1 edit',async()=>{await find(p,'ambuka');const n=field(p,'note').locator('[contenteditable=true]').first();await n.click();await p.keyboard.type('old app note');await field(p,'lexemeForm').locator('input').first().click();await wait(800)});
await step(p,'d1 sync',()=>sync(p,S+'/folder2'));await p.b.close();
const q=await go(5905,'/');q.me='Ben';await wait(7000);await step(q,'d1 colleague get',async()=>{await getProject(q,S+'/folder2/sena-3');return [await toasts(q),q.url()]});await q.b.close();
