import {start,shot,open,words,J} from './lib3.mjs'; import {addPic} from './libm.mjs';
const {browser, context} = await start(); const p=await context.newPage(); p.setDefaultTimeout(5000); const w=await words('A');
await open(p,'A',w.mwezi.id); await addPic(p,'photo2.png','new cap'); await p.waitForTimeout(3000); await shot(p,'t9'); J('body',await p.evaluate(()=>document.body.style.cssText+'|'+document.querySelectorAll('[role=dialog]').length+'|'+(document.elementFromPoint(1155,44)?.outerHTML??'').slice(0,300))); 
try { await p.getByRole('button',{name:/comment/i}).first().click(); J('ok',1);} catch(e) { J('err',e.message.slice(-900)); }
await p.locator('header button').filter({has: p.locator('.i-mdi-dots-vertical')}).first().click(); await p.waitForTimeout(500); J('menu',await p.getByRole('menuitem').allInnerTexts()); await shot(p,'t9m');
await browser.close();
