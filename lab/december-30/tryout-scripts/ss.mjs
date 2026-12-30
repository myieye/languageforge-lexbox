// ss.mjs <code>: folder sync B then A then B
import {go,wait,S,sync} from './lib.mjs';
for (const port of (process.argv[3]??'5902,5901').split(',')){const p=await go(+port,'/project/'+process.argv[2]+'/browse');p.me='Manager';await wait(4000);console.log(port,(await sync(p)).trim());await p.b.close()}
