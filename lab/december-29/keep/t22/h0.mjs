import {start,shot,sleep,log,words,find,brief,open,openMenu,btns} from './lib.mjs';
const {ctx,page}=await start('B'); const nk=(await find('B','nkhuku'))[0], mb=(await find('B','mbuzi'))[0];
await open(page,nk.id);await page.getByRole('button',{name:'Comments'}).first().click();await sleep(1500);await shot(page,'h0-com'); log(await page.locator('textarea,[contenteditable],input').evaluateAll(b=>b.map(x=>x.outerHTML.slice(0,160))).then(x=>x.slice(-2)));
await page.goto('/project/lab/browse'); await open(page,mb.id); await openMenu(page,'Merge with...'); await page.getByRole('dialog').getByRole('textbox').fill('nkhuku'); await sleep(1000); await page.getByTestId('merge-candidate').filter({hasText:'nkhuku'}).first().click(); await page.getByTestId('merge-preview').waitFor(); await sleep(500); await page.locator('[data-meaning]').last().scrollIntoViewIfNeeded(); await shot(page,'h0-m'); await btns(page.locator('[data-meaning]').last());
await ctx.close();
