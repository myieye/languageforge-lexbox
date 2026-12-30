import {start,shot,sleep,log,words,find,brief,open,openMenu,btns,fld,put,exchange} from './lib.mjs';
const {ctx,page}=await start('B'); const get1=async id=>(await words('B')).find(e=>e.id===id);
const step=async(n,f)=>{try{log('## '+n);await f()}catch(e){log('  !! '+e.message.split('\n')[0]);await shot(page,'c3-err-'+n)}};
const maji=(await find('B','maji'))[0], mwezi=(await find('B','mwezi'))[0], nkhuku=(await find('B','nkhuku'))[0];
await step('two-tabs',async()=>{const p2=await ctx.newPage(); await open(page,maji.id); await open(p2,maji.id);
 await fld(page,'note').click(); await page.keyboard.press('End'); await page.keyboard.type(' ONE'); // not left
 await p2.bringToFront(); await fld(p2,'note').click(); await p2.keyboard.press('End'); await p2.keyboard.type(' TWO'); await p2.keyboard.press('Tab'); await sleep(800);
 await put(p2,p2.locator('[data-field-id^="custom-8926"] [contenteditable]').first(),'elder TWO');
 await page.bringToFront(); await sleep(300); await page.keyboard.press('Tab'); await sleep(1000);
 log(brief(await get1(maji.id))); await shot(page,'c3-two1'); 
 // same meaning custom field both; gloss
 await fld(page,'gloss').click(); await page.keyboard.type('X'); await p2.bringToFront(); await fld(p2,'gloss').click(); await p2.keyboard.press('End'); await p2.keyboard.type('Y'); await p2.keyboard.press('Tab'); await sleep(600); await page.bringToFront(); await page.keyboard.press('Tab'); await sleep(800); log('gloss',brief(await get1(maji.id)));
 // delete word in p2 while typing in page
 await p2.close(); });
await step('dbl-meaning',async()=>{await open(page,mwezi.id); await page.getByRole('button',{name:'Add Meaning'}).dblclick(); await sleep(500); const d=page.getByRole('dialog'); log('dialogs',await d.count()); await put(page,fld(d.last(),'gloss'),'month'); await d.last().getByRole('button',{name:/^Add Meaning/}).dblclick(); await sleep(1000); log('dialogs',await d.count()); log(brief(await get1(mwezi.id))); if(await d.count()) await page.keyboard.press('Escape')});
await step('dbl-word',async()=>{const n=(await words('B')).length; await page.getByRole('button',{name:'New Word'}).dblclick(); await sleep(700); const d=page.getByRole('dialog'); await put(page,fld(d,'lexemeForm'),'mpando'); await put(page,fld(d,'gloss'),'chair'); await sleep(600); await shot(page,'c3-new'); await d.getByRole('button',{name:/Add Word|Create/}).dblclick(); await sleep(1500); log('added',(await words('B')).length-n, page.url())});
await step('back',async()=>{await open(page,nkhuku.id); await fld(page,'note').click(); await page.keyboard.press('End'); await page.keyboard.type(' before back'); await page.goBack(); await sleep(1500); log(page.url(),brief(await get1(nkhuku.id)).slice(0,120)); });
await step('switch',async()=>{await open(page,nkhuku.id); await fld(page,'note').click(); await page.keyboard.press('End'); await page.keyboard.type(' closing'); await page.getByRole('button',{name:'Close Dictionary'}).click(); await sleep(2500); await shot(page,'c3-home'); log(page.url(),brief(await get1(nkhuku.id)).slice(0,130))});
await ctx.close();
