import {start,api,E,http,hs,log,shot,words,sleep} from './lib.mjs'; import {cmp,OLD} from './cmp.mjs';
await http('A','B');hs('new');await http('A','B');
await cmp('A',await words('A'),'B',await words('B'),OLD);
const A=await start('A'),B=await start('B'); const a=A.page,b=B.page; await a.goto('/project/lab/browse'); await b.goto('/project/lab/activity'); await sleep(6000);
log('view A',JSON.stringify((await api(a,'getCustomViews'))[0])); log('view B',JSON.stringify((await api(b,'getCustomViews'))[0]));
for(const w of ['nyama','dzuwa']){const e=await E(a,w);log(w,JSON.stringify(await api(a,'getEntryReviews',[e.id])))}
await shot(b,'u3-bact'); await shot(a,'u3-a'); 
await b.goto('/project/lab/browse'); await sleep(3000); await shot(b,'u3-b');
await A.ctx.close(); await B.ctx.close();
