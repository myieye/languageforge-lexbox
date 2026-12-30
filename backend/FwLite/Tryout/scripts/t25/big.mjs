import {start,sleep,log,shot} from './lib.mjs';
const B=await start('D',{width:390,height:780},{profile:'big'}); const p=B.page; for(let i=0;i<60;i++){try{await p.goto('/');break}catch{await sleep(500)}}
await p.getByText('lab',{exact:true}).first().waitFor({timeout:60000}); const t=Date.now(); await p.getByText('lab',{exact:true}).first().click(); let last='';
for(let i=0;i<240;i++){const s=(await p.locator('body').innerText().catch(()=>'?')).replace(/\s+/g,' ').slice(0,160);if(s!==last){log(((Date.now()-t)/1000).toFixed(1),s);last=s;await p.screenshot({path:`shots/big-${i}.png`}).catch(()=>{})}if(/Filter 6000/.test(s)||await p.getByPlaceholder('').count()<0)break;await sleep(400);if(Date.now()-t>85000)break}
await B.ctx.close();
