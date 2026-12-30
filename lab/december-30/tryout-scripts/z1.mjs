import {go,step,wait,shot,toasts,find,field,S,dlg,sync,openViews,manage,watch} from './lib.mjs';
// two windows of the same word, rich undo
const p=await go(5902,'/project/kula/browse');await wait(5000);await find(p,'mbaŋ');
const q=watch(await p.c.newPage());await q.goto('http://localhost:5902/project/kula/browse');await wait(4000);await find(q,'mbaŋ');
const D=x=>field(x,'definition').locator('[contenteditable=true]').first();
await step(p,'z1 other window writes while I have undo',async()=>{await D(p).click();await p.keyboard.press('End');await p.keyboard.type(' AAA',{delay:30});await wait(1500);
 await D(q).click();await q.keyboard.press('Home');await q.keyboard.type('BBB ',{delay:30});await wait(500);await field(q,'lexemeForm').locator('input').first().click();await wait(1500);
 const a=[await D(p).innerText(),await D(q).innerText()];await p.keyboard.press('Control+z');await wait(1200);const b=[await D(p).innerText()];await field(p,'lexemeForm').locator('input').first().click();await wait(1500);return [a,b,await D(p).innerText(),await D(q).innerText()]});
await step(p,'z1 bold',async()=>{await D(p).click();await p.keyboard.press('Control+a');await p.keyboard.press('Control+b');await wait(300);const h=await D(p).innerHTML();await p.keyboard.press('Control+z');await wait(300);return [h.slice(0,200),(await D(p).innerHTML()).slice(0,200)]});
await step(p,'z1 undo in word input',async()=>{const i=field(p,'lexemeForm').locator('input').first();await i.click();await p.keyboard.press('End');await p.keyboard.type('qq');await D(p).click();await wait(900);await i.click();await p.keyboard.press('Control+z');await wait(400);const v=await i.inputValue();await D(p).click();await wait(900);return [v,await field(q,'lexemeForm').locator('input').first().inputValue()]});
await p.b.close();
