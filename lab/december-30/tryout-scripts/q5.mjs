import {go,step,wait,shot,field} from './lib.mjs';
for(const [name,url,flds] of [['lab','http://localhost:5902/project/sena-3/browse',['definition','sentence']]]){
const p=await go(5902,'/project/sena-3/browse',{phone:true});await p.addStyleTag({content:'[data-slot=scroll-area-viewport]{scroll-padding-bottom:5rem}'});await wait(5000);
const f=p.locator('input.real-input').first();await f.fill('ambuk');await wait(1500);await p.locator('[role=table] [role=row]').first().tap();await wait(1500);
for(const id of flds)for(const n of [0,1]){await p.setViewportSize({width:390,height:800});await wait(400);
 await step(p,`q5 ${name} ${id} ${n}`,async()=>{const el=field(p,id).locator('[contenteditable=true]').nth(n);await el.scrollIntoViewIfNeeded();await el.evaluate(e=>e.scrollIntoView({block:'center'}));await el.tap();await wait(400);await p.setViewportSize({width:390,height:460});await wait(900);await p.keyboard.type(' x');await wait(700);
 const r=await el.boundingBox();const b=await p.getByRole('button',{name:/Meaning$/}).evaluateAll(x=>x.map(e=>e.getBoundingClientRect()).map(r=>[r.left,r.top,r.right,r.bottom].map(Math.round)));
 await p.keyboard.press('Backspace');await p.keyboard.press('Backspace');return [r,b]})}
await p.b.close();}
