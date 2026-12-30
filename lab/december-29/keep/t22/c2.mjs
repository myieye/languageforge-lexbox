import {start,shot,sleep,log,words,find,brief,open,btns} from './lib.mjs';
const a=await start('A'); const k=(await find('A','khoma')).sort((a,b)=>a.homographNumber-b.homographNumber)[1];
await open(a.page,k.id); await btns(a.page); await a.page.mouse.move(200,500); await a.page.mouse.wheel(0,600); await sleep(600); await shot(a.page,'c2-phone2'); await a.page.mouse.wheel(0,3000); await sleep(600); await shot(a.page,'c2-phone3'); log(brief(k)); await a.ctx.close();
