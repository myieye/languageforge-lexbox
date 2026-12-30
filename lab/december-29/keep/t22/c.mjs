import {start,log,sleep} from './lib.mjs';
const {ctx,page}=await start('A'); page.on('console',m=>log(m.type(),m.text().slice(0,400))); page.on('requestfailed',r=>log('RF',r.url().slice(0,200),r.failure()?.errorText)); page.on('response',r=>r.status()>=400&&log(r.status(),r.url().slice(0,200)));
await page.goto('/project/lab/add-words'); await page.getByRole('button',{name:'Record a word'}).waitFor({timeout:60000}); await sleep(1000);
await page.getByRole('button',{name:'Record a word'}).click(); await sleep(1500); await page.getByRole('button',{name:'Stop recording'}).click(); await sleep(8000); await ctx.close();
