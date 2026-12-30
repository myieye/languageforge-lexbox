import {start,shot,sleep,log,words,find,brief,open,openMenu,exchange,put,fld,btns,cli,T} from './lib.mjs'; import fs from 'fs';
const {ctx,page}=await start('B'); const a=await start('A'); const p=a.page; const by=async(d,id)=>(await words(d)).find(e=>e.id===id);
const ops=(...l)=>{fs.writeFileSync(T+'/ops.txt',l.join('\n'));cli('fw','all',T+'/ops.txt')};
const mb=(await find('B','mbuzi'))[0], nk=(await find('B','nkhuku'))[0];
// comments on both, in B
const comment=async(pg,id,text)=>{await open(pg,id);await pg.getByRole('button',{name:'Comments'}).first().click();await sleep(600);await pg.getByRole('button',{name:'Start a conversation'}).click();await sleep(500);await pg.keyboard.type(text);await shot(pg,'h1-com');await pg.getByRole('button',{name:/^(Send|Comment|Post|Save|Start)/}).last().click();await sleep(700);await pg.keyboard.press('Escape');await sleep(300)};
try{await comment(page,nk.id,'is this right?')}catch(e){log('comment',e.message.split('\n')[0]);await btns(page.getByRole('dialog').last())}
await exchange('B','A'); cli('sync');
// A offline: example of nkhuku, custom field of the example, definition
await open(p,nk.id); await put(p,fld(p,'sentence'),'nkhuku ziwiri'); await put(p,p.locator('[data-field-id^="custom-6eea"] [contenteditable]').first(),'phone checker'); await put(p,fld(p,'definition'),'phone definition');
// B merges nkhuku into mbuzi, joining the meanings
await open(page,mb.id); await openMenu(page,'Merge with...'); await page.getByRole('dialog').getByRole('textbox').fill('nkhuku'); await sleep(1000); await page.getByTestId('merge-candidate').filter({hasText:'nkhuku'}).first().click(); await page.getByTestId('merge-preview').waitFor(); await sleep(500);
log(await page.getByText(/ stays\. /).innerText()); if((await page.getByText(/ stays\. /).innerText()).startsWith('nkh')) {await page.getByRole('button',{name:'Keep the other word'}).click();await sleep(500)}
await page.getByRole('button',{name:'Same meaning as...'}).first().click(); await sleep(300); await page.getByRole('menuitem').first().click(); await sleep(600); await shot(page,'h1-join'); log('summary',await page.getByTestId('merge-summary').innerText());
await page.getByRole('button',{name:'Merge words'}).click(); await sleep(1500); log(brief(await by('B',mb.id)));
ops('gloss|nkhuku|hen','def|mbuzi|fw goat def'); await exchange('B'); cli('sync'); await exchange('A','B','A'); cli('sync'); await exchange('A','B');
log('A',brief(await by('A',mb.id))); log('B',brief(await by('B',mb.id)));
await open(p,mb.id); await put(p,fld(p,'gloss'),'goat or hen');
await open(page,mb.id); await openMenu(page,/History/); await sleep(900); await page.getByRole('dialog').getByRole('button',{name:'Undo merge'}).click(); await sleep(1500);
await exchange('B'); cli('sync'); await exchange('A','B','A'); cli('sync'); await exchange('A','B');
for(const d of ['A','B'])for(const i of [mb.id,nk.id])log(d,brief(await by(d,i)));
cli('check'); await ctx.close(); await a.ctx.close();
