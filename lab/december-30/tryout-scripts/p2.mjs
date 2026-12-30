import {go,step,wait,shot,S,dlg} from './lib.mjs';
for(const vh of [800,420]){const q=await go(5902,'/project/kula/browse',{phone:true});await q.setViewportSize({width:390,height:vh});await wait(5000);
await step(q,'p2 '+vh,async()=>{await q.getByRole('button',{name:/^New/}).tap();await wait(1500);
return await q.evaluate(()=>{let e=document.querySelector('[role=toolbar]'),o=[];while(e&&e.getAttribute('role')!=='dialog'){const r=e.getBoundingClientRect();o.push([e.className.slice(0,120),Math.round(r.top),Math.round(r.bottom),e.scrollHeight,e.clientHeight]);e=e.parentElement}const r=e.getBoundingClientRect();o.push([e.className.slice(0,300),r.top,r.bottom]);return o})});await q.b.close()}
