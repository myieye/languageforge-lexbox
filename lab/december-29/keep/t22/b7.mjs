import {start,shot,sleep,log,words,find,brief,open,openMenu,btns,fld,put} from './lib.mjs';
const {ctx,page}=await start('B'); const get1=async id=>(await words('B')).find(e=>e.id===id);
await page.goto('/project/lab/browse'); await page.getByRole('button',{name:'Headword'}).waitFor({timeout:60000}); await sleep(1500);
await page.getByRole('button',{name:'Headword'}).click(); await sleep(400); log(await page.getByRole('menuitemradio').or(page.getByRole('menuitem')).allInnerTexts());
await page.getByText('Gloss A-Z').or(page.getByRole('menuitemradio',{name:/Gloss/})).first().click(); await sleep(1500); await shot(page,'b7-gloss');
// open row 'anger' (meaning 2 of dzuwa)
await page.getByRole('row',{name:/anger/}).or(page.locator('[role=row],button').filter({hasText:'anger'})).first().click(); await sleep(1500); await shot(page,'b7-anger'); log(page.url());
// edit gloss: anger -> zeal; row moves
const g=page.locator('[data-field-id="gloss"]').nth(1).locator('input,[contenteditable]').first(); await put(page,g,'zeal'); await sleep(1200); await shot(page,'b7-zeal'); log(page.url(), await page.locator('header').last().innerText().catch(()=>''));
await page.getByRole('button',{name:'Previous word'}).click(); await sleep(1000); log(page.url()); await shot(page,'b7-prev');
await ctx.close();
