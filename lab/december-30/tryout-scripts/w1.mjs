import {go,step,wait,shot,sync,S} from './lib.mjs';
const p=await go(5905,'/',{phone:false});await wait(5000);const t=Date.now();await p.goto('http://localhost:5905/project/sena-3/browse');
await step(p,'w1 open',async()=>{for(let i=0;i<60;i++){await wait(1000);if(i==2)await shot(p,'w1_wait');if(await p.locator('[role=table] [role=row]').first().innerText().catch(()=>'')){break}}return Date.now()-t});
await wait(2000);await step(p,'w1 opened',async()=>(await p.locator('body').innerText()).slice(0,300));
await step(p,'w1 activity',async()=>{await p.getByText('Activity').first().click();await wait(3000);return (await p.locator('body').innerText()).slice(200,900)});
await p.b.close();
