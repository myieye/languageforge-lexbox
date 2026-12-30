import {start,shot,sleep,log,words,find,brief,open,exchange,fld,put,openMenu,btns,cli,png} from './lib.mjs';
const {ctx,page}=await start('B'); const a=await start('A');
const [k1,k2]=(await find('B','khoma')).sort((a,b)=>a.homographNumber-b.homographNumber);
const show=async(d)=>{for(const id of [k1.id,k2.id])log(d,brief(await get1(d,id)))}; const get1=async(d,id)=>(await words(d)).find(e=>e.id===id);
const addEx=async(p,text,chk)=>{await p.getByRole('button',{name:'Add Example'}).first().click();const dlg=p.getByRole('dialog');await dlg.waitFor();await sleep(400);await put(p,fld(dlg,'sentence'),text);await dlg.getByRole('button',{name:'More fields'}).click();await sleep(200);await p.getByRole('menuitem',{name:'Checked by'}).or(p.getByRole('button',{name:'Checked by'})).first().click();await sleep(300);await p.keyboard.type(chk);await dlg.getByRole('button',{name:/^Add Example/}).click();await dlg.waitFor({state:'hidden'})};
const cf=async(p,name,text,last)=>{const m=p.getByRole('button',{name:'More fields'});await (last?m.last():m.first()).click();await sleep(300);await p.getByRole('menuitem',{name}).or(p.getByRole('button',{name})).first().click();await sleep(400);await p.keyboard.type(text);await p.keyboard.press('Tab');await sleep(400)};
await open(page,k1.id); await addEx(page,'khoma ya nyumba','Rosa');
await open(page,k2.id); await cf(page,'Elder','Uncle'); await addEx(page,'khoma ikulu','Pedro');
await exchange('B','A'); await show('B');
await open(a.page,k2.id); await shot(a.page,'b3-phone');
await put(a.page,fld(a.page,'gloss'),'wall of a house'); await put(a.page,a.page.locator('[data-field-id^="custom-8926"] [contenteditable]').first(),'Uncle Joao');
await a.page.getByRole('button',{name:'Add Meaning'}).click(); await sleep(400); const dlg=a.page.getByRole('dialog'); await put(a.page,fld(dlg,'gloss'),'mud fence'); await shot(a.page,'b3-phone-m'); await dlg.getByRole('button',{name:/^Add Meaning/}).click(); await sleep(800);
log('A before exchange'); log(brief(await get1('A',k2.id)));
// B merges
await open(page,k1.id); await openMenu(page,'Merge with...'); await page.getByRole('dialog').getByRole('textbox').fill('khoma'); await sleep(800); await shot(page,'b3-pick');
await page.getByTestId('merge-candidate').first().click(); await page.getByTestId('merge-preview').waitFor(); await sleep(500); await shot(page,'b3-merge'); await btns(page.locator('main'));
log('summary',await page.getByTestId('merge-summary').innerText()); log('url',page.url());
await page.getByRole('button',{name:'Merge words'}).click(); await sleep(1500); await shot(page,'b3-merged'); await show('B');
await ctx.close(); await a.ctx.close();
