import {start,shot,sleep,log,words,find,brief,open,exchange,fld,put,openMenu,btns,cli} from './lib.mjs';
const {ctx,page}=await start('B');
const [k1,k2]=(await find('B','khoma')).sort((a,b)=>a.homographNumber-b.homographNumber);
await open(page,k1.id);
await put(page,fld(page,'definition'),'the side of a house'); await put(page,fld(page,'note'),'seen in the village');
// More fields on the word, meaning
const more=page.getByRole('button',{name:'More fields'});
await more.first().click(); await sleep(300); await shot(page,'b2-more'); await page.getByRole('menuitem',{name:'Elder'}).click(); await sleep(300); await page.keyboard.type('Grandmother'); await page.keyboard.press('Tab'); await sleep(400);
await more.last().click(); await page.getByRole('menuitem',{name:'Usage tips'}).click(); await sleep(300); await page.keyboard.type('formal speech'); await page.keyboard.press('Tab'); await sleep(400);
await page.getByRole('button',{name:'Add Example'}).click(); await sleep(500); await shot(page,'b2-ex');
log('ids',await page.locator('[data-field-id]').evaluateAll(b=>[...new Set(b.map(x=>x.dataset.fieldId))]));
await btns(page); 
log(brief((await find('B','khoma'))[0]));
await ctx.close();
