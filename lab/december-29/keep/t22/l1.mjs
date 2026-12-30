import {start,shot,sleep,log,words,find,brief,open,openMenu,exchange,put,fld,btns,cli,T} from './lib.mjs'; import fs from 'fs';
const {ctx,page}=await start('B'); const step=async(n,f)=>{try{log('## '+n);await f()}catch(e){log('  !! '+e.message.split('\n')[0]);await shot(page,'l1-err-'+n)}};
await step('dups',async()=>{await page.goto('/project/lab/browse');await sleep(2000);await page.getByRole('button',{name:'Possible duplicates'}).click();await sleep(2500);await shot(page,'l1-dups')});
await step('tasks',async()=>{await page.getByRole('button',{name:'Tasks'}).click();await sleep(2000);await shot(page,'l1-tasks')});
await step('activity',async()=>{await page.getByRole('button',{name:'Activity'}).click();await sleep(2500);await shot(page,'l1-act')});
await step('dash',async()=>{await page.getByRole('button',{name:'Dashboard'}).click();await sleep(2500);await shot(page,'l1-dash')});
await step('filter',async()=>{await page.getByRole('button',{name:'Browse'}).click();await sleep(1500);await page.getByRole('button',{name:'Toggle filters'}).click();await sleep(700);await shot(page,'l1-filter')});
await ctx.close();
